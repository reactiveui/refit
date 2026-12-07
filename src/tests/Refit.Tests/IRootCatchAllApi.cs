// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Fixture whose root routes take a caller value that may start with a slash.</summary>
public interface IRootCatchAllApi
{
    /// <summary>Root catch-all whose value is split on slashes and escaped per segment.</summary>
    /// <param name="path">The caller-supplied path.</param>
    /// <returns>The response body.</returns>
    [Get("/{**path}")]
    Task<string> GetRoundTrip(string path);

    /// <summary>Root catch-all whose caller-encoded value is used verbatim.</summary>
    /// <param name="path">The caller-supplied, already encoded path.</param>
    /// <returns>The response body.</returns>
    [Get("/{**path}")]
    Task<string> GetEncoded([Encoded] string path);

    /// <summary>Root catch-all whose path is re-encoded with an explicit <see cref="UriFormat"/>.</summary>
    /// <param name="path">The caller-supplied path.</param>
    /// <returns>The response body.</returns>
    [Get("/{**path}")]
    [QueryUriFormat(UriFormat.Unescaped)]
    Task<string> GetUnescaped(string path);

    /// <summary>Root catch-all whose caller-encoded value is decoded by an <see cref="UriFormat.Unescaped"/> re-encode.</summary>
    /// <param name="path">The caller-supplied, already encoded path.</param>
    /// <returns>The response body.</returns>
    [Get("/{**path}")]
    [QueryUriFormat(UriFormat.Unescaped)]
    Task<string> GetEncodedUnescaped([Encoded] string path);

    /// <summary>Root single-segment route whose caller-encoded value is used verbatim.</summary>
    /// <param name="id">The caller-supplied, already encoded segment.</param>
    /// <returns>The response body.</returns>
    [Get("/{id}")]
    Task<string> GetEncodedSegment([Encoded] string id);
}
