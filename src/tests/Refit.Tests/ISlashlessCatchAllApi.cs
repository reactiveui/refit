// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Fixture whose catch-all routes have no leading slash, so the caller value starts the relative reference.
/// Only <see cref="UrlResolutionMode.Rfc3986"/> accepts these routes.</summary>
public interface ISlashlessCatchAllApi
{
    /// <summary>Catch-all whose value is split on slashes and escaped per segment.</summary>
    /// <param name="path">The caller-supplied path.</param>
    /// <returns>The response body.</returns>
    [Get("{**path}")]
    Task<string> GetRoundTrip(string path);

    /// <summary>Catch-all whose caller-encoded value starts the relative reference verbatim.</summary>
    /// <param name="path">The caller-supplied, already encoded path.</param>
    /// <returns>The response body.</returns>
    [Get("{**path}")]
    Task<string> GetEncoded([Encoded] string path);
}
