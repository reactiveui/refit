// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace Refit.Tests;

/// <summary>Response-size and cancellation boundaries for the generated request runtime helper.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>Verifies a declared oversized materialized response is rejected before deserialization.</summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Test]
    public async Task SendAsyncRejectsDeclaredOversizedResponse()
    {
        var serializer = new RecordingContentSerializer
        {
            DeserializedValue = new GeneratedResult(DeserializedResultValue),
        };
        var handler = new CapturingHandler(
            static (_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("oversized"), }));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = CreateSettings(serializer);
        settings.MaxResponseContentLength = 4;

        var exception = await Assert
            .That(
                () => GeneratedRequestRunner.SendAsync<GeneratedResult, GeneratedResult>(
                    client,
                    request,
                    settings,
                    isApiResponse: false,
                    shouldDisposeResponse: true,
                    bufferBody: false,
                    CancellationToken.None))
            .ThrowsExactly<ApiException>();

        await Assert.That(exception!.InnerException).IsTypeOf<ResponseContentLimitExceededException>();
        await Assert.That(serializer.DeserializeCallCount).IsEqualTo(0);
    }

    /// <summary>Verifies actual bytes defeat a false-small Content-Length and are rejected before deserialization.</summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Test]
    public async Task SendAsyncRejectsActualBytesBeyondDeclaredLength()
    {
        var handler = new CapturingHandler(
            static (_, _) =>
            {
                var content = new StreamContent(new MemoryStream("oversized"u8.ToArray()));
                content.Headers.ContentLength = 1;
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content, });
            });
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = CreateSettings();
        settings.MaxResponseContentLength = 4;

        var exception = await Assert
            .That(
                () => GeneratedRequestRunner.SendAsync<string, string>(
                    client,
                    request,
                    settings,
                    isApiResponse: false,
                    shouldDisposeResponse: true,
                    bufferBody: false,
                    CancellationToken.None))
            .ThrowsExactly<ApiException>();

        await Assert.That(exception!.InnerException).IsTypeOf<ResponseContentLimitExceededException>();
    }

    /// <summary>Verifies a response at the configured byte limit is returned unchanged.</summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Test]
    public async Task SendAsyncAcceptsResponseAtConfiguredLimit()
    {
        const string body = "bounded";
        var handler = new CapturingHandler(
            static (_, _) => Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body), }));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = CreateSettings();
        settings.MaxResponseContentLength = body.Length;

        var result = await GeneratedRequestRunner.SendAsync<string, string>(
            client,
            request,
            settings,
            isApiResponse: false,
            shouldDisposeResponse: true,
            bufferBody: false,
            CancellationToken.None);

        await Assert.That(result).IsEqualTo(body);
    }

    /// <summary>Verifies caller cancellation reaches the default exception factory's error-body capture.</summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Test]
    public async Task DefaultExceptionFactoryCancelsErrorContentRead()
    {
        using var cancellationSource = new CancellationTokenSource();
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test");
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            RequestMessage = request,
            Content = new StringContent("error"),
        };
        var settings = CreateSettings();
        await cancellationSource.CancelAsync();

        await Assert
            .That(
                async () => await settings.Exceptions
                    .CreateExceptionAsync(response, cancellationSource.Token))
            .ThrowsExactly<OperationCanceledException>();
    }
}
