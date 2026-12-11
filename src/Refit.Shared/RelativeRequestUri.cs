// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit;

/// <summary>Builds relative request references that always resolve against the client's configured authority.</summary>
internal static class RelativeRequestUri
{
    /// <summary>The prefix that turns a <c>//</c>-leading path into an absolute-path reference with the same path.</summary>
    private const string NetworkPathEscapePrefix = "/.";

    /// <summary>Creates a relative <see cref="Uri"/> for a request path and query.</summary>
    /// <param name="relativePath">The expanded path and query, with dynamic segments already escaped.</param>
    /// <returns>A relative reference that keeps the base address's scheme and authority when merged.</returns>
    internal static Uri Create(string relativePath) =>
        new(PreventNetworkPathReference(relativePath), UriKind.Relative);

    /// <summary>Escapes a route parameter as path data.</summary>
    /// <param name="value">The formatted parameter or one section of a catch-all parameter.</param>
    /// <param name="prefix">The expanded route before this parameter, when it can include a query.</param>
    /// <returns>The escaped value.</returns>
    internal static string EscapePathParameter(string value, ReadOnlySpan<char> prefix = default)
    {
        ThrowIfDotSegment(value.AsSpan(), prefix);
        return StringHelpers.EscapeDataString(value);
    }

    /// <summary>Rejects path navigation in a formatted route parameter.</summary>
    /// <param name="value">The formatted value.</param>
    /// <param name="prefix">The expanded route before this parameter.</param>
    /// <exception cref="ArgumentException">The value is a dot segment.</exception>
    internal static void ThrowIfDotSegment(ReadOnlySpan<char> value, ReadOnlySpan<char> prefix)
    {
        // URI escaping leaves dots unchanged, so the HTTP client would normalize them as path navigation.
        if (((value.Length == 1 && value[0] == '.') || (value.Length == 2 && value[0] == '.' && value[1] == '.'))
            && prefix.IndexOf('?') < 0)
        {
            throw new ArgumentException("Route parameter values cannot contain a dot segment.", nameof(value));
        }
    }

    /// <summary>Rewrites a path that starts with two separators so it can't be read as a network-path reference.</summary>
    /// <param name="relativePath">The expanded path and query.</param>
    /// <returns><paramref name="relativePath"/>, prefixed with <c>/.</c> when its first two characters are each <c>/</c> or <c>\</c>.</returns>
    internal static string PreventNetworkPathReference(string relativePath)
    {
        // A caller value such as "/evil.example/x" in a "/{**path}" route expands to "//evil.example/x", which RFC 3986
        // reads as a new authority, so the request (and its credentials) would go to evil.example. System.Uri also turns
        // a leading "\" into "/" for http(s), so "\/evil.example" does the same. RFC 3986 section 5.2.4 removes the "/."
        // segment during the merge, which leaves the same path on the configured host.
        return relativePath.Length >= 2 && IsPathSeparator(relativePath[0]) && IsPathSeparator(relativePath[1])
            ? NetworkPathEscapePrefix + relativePath
            : relativePath;
    }

    /// <summary>Determines whether a character separates path segments once System.Uri normalizes an http(s) path.</summary>
    /// <param name="character">The character to test.</param>
    /// <returns><see langword="true"/> for <c>/</c> and <c>\</c>.</returns>
    private static bool IsPathSeparator(char character) => character is '/' or '\\';
}
