// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Reflection.Tests;

/// <summary>Tests for the route-candidate check on parsed method parameters.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed class RestMethodInfoRouteCandidateTests
{
    /// <summary>Verifies <see cref="RestMethodInfoInternal.IsRouteCandidate"/> excludes non-route parameters and accepts route parameters.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task RestMethodInfoInternalIsRouteCandidateExcludesNonRouteParameters()
    {
        static void Sample(
            int id,
            [Url] string url,
            [Body] string body,
            [HeaderCollection] IDictionary<string, string> headers,
            [Property] string prop,
            CancellationToken ct) =>
            _ = (id, url, body, headers, prop, ct);

        var parameters = ((Delegate)Sample).Method.GetParameters();
        await Assert.That(RestMethodInfoInternal.IsRouteCandidate(parameters[0])).IsTrue();
        for (var i = 1; i < parameters.Length; i++)
        {
            await Assert.That(RestMethodInfoInternal.IsRouteCandidate(parameters[i])).IsFalse();
        }
    }
}
