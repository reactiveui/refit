// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Tests for how a request is prepared before it is sent.</summary>
public sealed class RequestExecutionHelpersPrepareTests
{
    /// <summary>The token the authorization getter returns.</summary>
    private const string Token = "token";

    /// <summary>Verifies the authorization token is filled in only when the options ask for it.</summary>
    /// <param name="applyAuthorizationHeader">Whether the options apply the header.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AuthorizationTokenIsFilledInOnlyWhenRequested(bool applyAuthorizationHeader)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://api/x");
        request.Headers.Authorization = new("Bearer");
        var settings = new RefitSettings { AuthorizationHeaderValueGetter = static (_, _) => new ValueTask<string>(Token) };
        RequestExecutionOptions options = new(false, false, false, applyAuthorizationHeader);

        await RequestExecutionHelpers.PrepareRequestAsync(request, settings, options, CancellationToken.None);

        await Assert.That(request.Headers.Authorization?.Parameter).IsEqualTo(applyAuthorizationHeader ? Token : null);
    }
}
