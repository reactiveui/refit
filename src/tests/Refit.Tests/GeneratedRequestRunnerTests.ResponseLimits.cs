// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks response limits through the generated client runtime.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>The widest generated response or frame, in bytes.</summary>
    private const int MaxSampleLength = 64;

    /// <summary>The largest read size used to split sample responses.</summary>
    private const int MaxSampleChunk = 12;

    /// <summary>Compares the client outcome to the actual body size with different headers and read boundaries.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task SendAsync_ResponseLimit_UsesActualByteLength(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf('x', 'é', '日').Array[0, MaxSampleLength], Gen.Int[0, MaxSampleLength], Gen.Int[1, MaxSampleChunk], Gen.OneOf<long?>(null, 0, 1), Gen.Bool)
            .SampleAsync(async (chars, limit, chunk, declaredLength, useString) =>
            {
                var body = new string(chars);
                var bytes = Encoding.UTF8.GetBytes(useString ? body : $"{{\"name\":\"{body}\"}}");
                using var content = new StreamContent(new ResponseChunkStream(bytes, chunk));
                content.Headers.ContentLength = declaredLength;

                using var handler = new CapturingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
                using var client = CreateClient(handler);
                using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
                var settings = new RefitSettings { MaxResponseContentLength = limit };
                var expectedSuccess = bytes.Length <= limit && declaredLength.GetValueOrDefault() <= limit;
                if (useString)
                {
                    var read = async () => await GeneratedRequestRunner.SendAsync<string, string>(client, request, settings, false, true, false, cancellationToken);
                    if (expectedSuccess)
                    {
                        await Assert.That(await read()).IsEqualTo(body);
                    }
                    else
                    {
                        await Assert.That(read).ThrowsExactly<ApiException>();
                    }

                    return;
                }

                // ApiResponse separates an unsuccessful read from the HTTP status code.
                using var result = await GeneratedRequestRunner.SendAsync<ApiResponse<JsonLineRecord>, JsonLineRecord>(client, request, settings, true, false, false, cancellationToken);
                await Assert.That(result!.Error is null).IsEqualTo(expectedSuccess);
                await Assert.That(result.Content?.Name).IsEqualTo(expectedSuccess ? body : null);
            });

    /// <summary>Checks both parsers yield each accepted frame, then stop at the first frame outside the limit.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task StreamingResponse_FrameLimit_IsIndependentOfReadBoundaries(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaxSampleLength], Gen.Int[1, MaxSampleChunk], Gen.OneOf("\n", "\r\n", "\r"), Gen.Bool, Gen.Bool)
            .SampleAsync(async (length, chunk, separator, sse, overLimit) =>
            {
                var lineEnding = !sse && separator == "\r" ? "\r\n" : separator;
                var value = new string('é', length);
                var frame = sse ? $": note{lineEnding}data: \"{value}\"" : $"\"{value}\"";
                var frameSize = Encoding.UTF8.GetByteCount(frame) - (sse ? lineEnding.Length : 0);
                var frameEnding = sse ? lineEnding + lineEnding : lineEnding;
                var body = sse ? $"\uFEFF{lineEnding}" : string.Empty;
                body += frame + frameEnding + (overLimit ? frame + ' ' : frame) + frameEnding;
                var bytes = Encoding.UTF8.GetBytes(body);
                using var content = new StreamContent(new ResponseChunkStream(bytes, chunk));
                content.Headers.ContentType = new(sse ? "text/event-stream" : "application/x-ndjson");
                using var handler = new CapturingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
                using var client = CreateClient(handler);
                using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
                var settings = new RefitSettings { MaxStreamingFrameLength = frameSize };

                await using var items = GeneratedRequestRunner.StreamAsync<string>(client, request, settings, CancellationToken.None, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);
                await Assert.That(await items.MoveNextAsync()).IsTrue();
                await Assert.That(items.Current).IsEqualTo(value);
                if (overLimit)
                {
                    await Assert.That(async () => await items.MoveNextAsync()).ThrowsExactly<InvalidDataException>();
                    return;
                }

                await Assert.That(await items.MoveNextAsync()).IsTrue();
                await Assert.That(items.Current).IsEqualTo(value);
                await Assert.That(await items.MoveNextAsync()).IsFalse();
            });

    /// <summary>Checks that a body buffered by a handler still has to fit the limit.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task SendAsync_PrebufferedResponse_ChecksTheActualLength(CancellationToken cancellationToken)
    {
        using var content = new StringContent("{\"value\":42}");
        await content.LoadIntoBufferAsync(cancellationToken);
        content.Headers.ContentLength = 1;
        using var handler = new CapturingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var serializer = new RecordingContentSerializer();
        var settings = new RefitSettings(serializer) { MaxResponseContentLength = 1 };

        await Assert.That(async () => await GeneratedRequestRunner.SendAsync<GeneratedResult, GeneratedResult>(client, request, settings, false, true, false, cancellationToken))
            .ThrowsExactly<ApiException>();
        await Assert.That(serializer.DeserializeCallCount).IsEqualTo(0);
    }

    /// <summary>Verifies cancellation interrupts an error body read after the response headers arrived.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task SendVoidAsync_CancelDuringErrorBody_StopsReading(CancellationToken cancellationToken)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await using var stream = new CancelOnReadResponseStream(source);
        using var handler = new CapturingHandler(
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StreamContent(stream) }));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        await Assert.That(async () => await GeneratedRequestRunner.SendVoidAsync(client, request, new(), false, source.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(source.IsCancellationRequested).IsTrue();
    }

    /// <summary>A response stream that splits bytes into small reads and has no known length.</summary>
    /// <param name="bytes">The response bytes.</param>
    /// <param name="chunk">The maximum number of bytes per read.</param>
    private sealed class ResponseChunkStream(byte[] bytes, int chunk) : MemoryStream(bytes, false)
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);

        /// <inheritdoc/>
        public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            var buffer = new byte[chunk];
            int read;
            while ((read = await ReadAsync(buffer, cancellationToken)) != 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
    }

    /// <summary>A response stream that cancels the request during its first read.</summary>
    /// <param name="source">The source to cancel.</param>
    private sealed class CancelOnReadResponseStream(CancellationTokenSource source) : MemoryStream
    {
        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await source.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
            return 0;
        }
    }
}
