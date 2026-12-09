// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Send-path tests covering <see cref="RefitSettings.TransportExceptionFactory"/> behavior.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>Verifies the default transport factory invokes redaction once before returning or throwing its error.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task SendAsync_TransportFailure_HonorsRedaction(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Char['a', 'z'].Array[1, 32], Gen.Bool, Gen.Bool).SampleAsync(async (chars, wrap, redact) =>
        {
            var value = new string(chars);
            var settings = CreateSettings();
            var redactions = 0;
            if (redact)
            {
                settings.ExceptionRedactor = exception =>
                {
                    redactions++;
                    exception.RequestMessage.Headers.Authorization = null;
                };
            }

            using var client = CreateClient(new CapturingHandler(static (_, _) => throw new HttpRequestException("Transport failed.")));
            using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
            request.Headers.Authorization = new("Bearer", value);
            ApiRequestException? error;
            if (wrap)
            {
                using var result = await GeneratedRequestRunner.SendAsync<ApiResponse<string>, string>(client, request, settings, true, false, false, cancellationToken);
                error = await Assert.That(result?.Error).IsTypeOf<ApiRequestException>();
            }
            else
            {
                error = await Assert.That(async () => await GeneratedRequestRunner.SendAsync<string, string>(client, request, settings, false, true, false, cancellationToken))
                    .ThrowsExactly<ApiRequestException>();
            }

            await Assert.That(error?.RequestMessage?.Headers?.Authorization?.Parameter).IsEqualTo(redact ? null : value);
            await Assert.That(redactions).IsEqualTo(redact ? 1 : 0);
        });

    /// <summary>Verifies a cancellation the caller did not request (for example an <see cref="HttpClient"/> timeout) is still wrapped in <see cref="ApiRequestException"/>.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task SendAsyncWrapsCancellationWhenCallerTokenNotSignalled()
    {
        var handler = new CapturingHandler(
            static (_, _) => throw new TaskCanceledException("timeout"));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);

        var thrown = await Assert
            .That(
                () => GeneratedRequestRunner.SendAsync<string, string>(
                    client,
                    request,
                    CreateSettings(),
                    isApiResponse: false,
                    shouldDisposeResponse: true,
                    bufferBody: false,
                    CancellationToken.None))
            .ThrowsExactly<ApiRequestException>();

        await Assert.That(thrown?.InnerException is OperationCanceledException).IsTrue();
    }

    /// <summary>Verifies a custom <see cref="RefitSettings.TransportExceptionFactory"/> controls the exception surfaced from the send path.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task SendAsyncHonorsCustomTransportExceptionFactory()
    {
        var settings = CreateSettings();
        settings.TransportExceptionFactory = static (_, _, _) => new InvalidOperationException("mapped by factory");
        var handler = new CapturingHandler(
            static (_, _) => throw new HttpRequestException("boom"));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);

        var thrown = await Assert
            .That(
                () => GeneratedRequestRunner.SendAsync<string, string>(
                    client,
                    request,
                    settings,
                    isApiResponse: false,
                    shouldDisposeResponse: true,
                    bufferBody: false,
                    CancellationToken.None))
            .ThrowsExactly<InvalidOperationException>();

        await Assert.That(thrown?.Message).IsEqualTo("mapped by factory");
    }
}
