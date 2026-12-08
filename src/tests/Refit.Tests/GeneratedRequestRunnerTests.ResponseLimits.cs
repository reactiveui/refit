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

    /// <summary>The longest an observable test waits for a terminal notification.</summary>
    private static readonly TimeSpan ObservableTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Compares the client outcome to the actual body size with different headers and read boundaries.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task SendAsync_ResponseLimit_UsesActualByteLength(CancellationToken cancellationToken) =>
        Gen.Select(
                Gen.OneOf('x', 'é', '日').Array[0, MaxSampleLength],
                Gen.OneOf(Gen.Int[0, MaxSampleLength].Select(static size => (int?)size), Gen.Const((int?)null)),
                Gen.Int[1, MaxSampleChunk],
                Gen.OneOf<long?>(null, 0, 1),
                Gen.Bool)
            .SampleAsync(async (chars, limit, chunk, declaredLength, useString) =>
            {
                var body = new string(chars);
                var bytes = Encoding.UTF8.GetBytes(useString ? body : $"{{\"name\":\"{body}\"}}");
                var stream = new ResponseChunkStream(bytes, chunk);
                using var content = new StreamContent(stream);
                content.Headers.ContentLength = declaredLength;

                using var handler = new CapturingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
                using var client = CreateClient(handler);
                using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
                var settings = new RefitSettings { MaxResponseContentLength = limit };
                var expectedSuccess = limit is null || (bytes.Length <= limit && declaredLength.GetValueOrDefault() <= limit);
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

                    var expectedRead = declaredLength > limit
                        ? 0
                        : Math.Min(bytes.Length, (limit ?? bytes.Length) + 1);
                    await Assert.That(stream.BytesRead).IsEqualTo(expectedRead);
                    await Assert.That(stream.CopyCalls).IsEqualTo(0);
                    return;
                }

                // ApiResponse separates an unsuccessful read from the HTTP status code.
                using var result = await GeneratedRequestRunner.SendAsync<ApiResponse<JsonLineRecord>, JsonLineRecord>(client, request, settings, true, false, false, cancellationToken);
                await Assert.That(result?.Error is null).IsEqualTo(expectedSuccess);

                // With limits off, deserialization keeps the original empty-body shortcut.
                var empty = limit is null && declaredLength == 0;
                await Assert.That(result?.Content?.Name).IsEqualTo(expectedSuccess && !empty ? body : null);
            });

    /// <summary>Verifies each subscription starts its own request and receives the accepted prefix before the frame error.</summary>
    /// <param name="sse">Whether to send server-sent events instead of JSON Lines.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ObservableStreaming_OverLimitFrame_IsReportedAfterTheAcceptedPrefix(bool sse, CancellationToken cancellationToken)
    {
        const string item = "first";
        var prefix = sse ? $"data: \"{item}\"\n\n" : $"\"{item}\"\n";
        var body = sse ? $"{prefix}data: \"next item\"\n\n" : $"{prefix}\"next item\"\n";
        var requests = 0;
        using var handler = new CapturingHandler((_, _) =>
        {
            _ = Interlocked.Increment(ref requests);
            var content = new StringContent(body, Encoding.UTF8, sse ? "text/event-stream" : "application/x-ndjson");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        using var client = CreateClient(handler);
        var settings = new RefitSettings { MaxStreamingFrameLength = prefix.TrimEnd('\n').Length };
        var observable = StreamingResponse.ToObservable(() => GeneratedRequestRunner.StreamAsync<string>(
            client,
            new(HttpMethod.Get, RelativeResourcePath),
            settings,
            CancellationToken.None,
            cancellationToken));

        await Assert.That(requests).IsEqualTo(0);
        var first = new RecordingObserver<string?>();
        var second = new RecordingObserver<string?>();
        using var firstSubscription = observable.Subscribe(first);
        using var secondSubscription = observable.Subscribe(second);
        await Task.WhenAll(first.Terminated.Task, second.Terminated.Task).WaitAsync(ObservableTimeout, cancellationToken);

        const int subscriptionCount = 2;
        string?[] expected = [item];
        await Assert.That(requests).IsEqualTo(subscriptionCount);
        await Assert.That(first.Snapshot()).IsEquivalentTo(expected);
        await Assert.That(second.Snapshot()).IsEquivalentTo(expected);
        await Assert.That(first.Error).IsTypeOf<InvalidDataException>();
        await Assert.That(second.Error).IsTypeOf<InvalidDataException>();
    }

    /// <summary>Checks both parsers yield each accepted frame, then stop at the first frame outside the limit.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task StreamingResponse_FrameLimit_IsIndependentOfReadBoundaries(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaxSampleLength], Gen.Int[1, MaxSampleChunk], Gen.OneOf("\n", "\r\n", "\r"), Gen.Bool, Gen.Bool, Gen.Bool)
            .SampleAsync(async (length, chunk, separator, sse, overLimit, disableLimit) =>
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
                var settings = new RefitSettings { MaxStreamingFrameLength = disableLimit ? null : frameSize };

                await using var items = GeneratedRequestRunner.StreamAsync<string>(client, request, settings, CancellationToken.None, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);
                await Assert.That(await items.MoveNextAsync()).IsTrue();
                await Assert.That(items.Current).IsEqualTo(value);
                if (overLimit && !disableLimit)
                {
                    await Assert.That(async () => await items.MoveNextAsync()).ThrowsExactly<InvalidDataException>();
                    return;
                }

                await Assert.That(await items.MoveNextAsync()).IsTrue();
                await Assert.That(items.Current).IsEqualTo(value);
                await Assert.That(await items.MoveNextAsync()).IsFalse();
            });

    /// <summary>Verifies an override affects only the Refit client configured with it.</summary>
    /// <param name="useReflection">Whether to use the reflection request builder.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ResponseLimitOverride_IsPerClient(bool useReflection, CancellationToken cancellationToken)
    {
        const string body = "report";
        using var handler = new CapturingHandler(static (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }));
        using var client = CreateClient(handler);
        var restricted = CreateApi(new() { MaxResponseContentLength = 1 });
        var expanded = CreateApi(new() { MaxResponseContentLength = body.Length });
        var unlimited = CreateApi(new() { MaxResponseContentLength = null });

        await Assert.That(await expanded.GetWithCancellationAndReturn(cancellationToken)).IsEqualTo(body);
        await Assert.That(await unlimited.GetWithCancellationAndReturn(cancellationToken)).IsEqualTo(body);
        await Assert.That(async () => await restricted.GetWithCancellationAndReturn(cancellationToken)).ThrowsExactly<ApiException>();

        ICancellableApi CreateApi(RefitSettings settings) => useReflection
            ? RestService.For(client, RequestBuilder.ForType<ICancellableApi>(settings))
            : RestService.ForGenerated<ICancellableApi>(client, settings);
    }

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
        /// <summary>Gets the bytes delivered to the caller.</summary>
        public int BytesRead { get; private set; }

        /// <summary>Gets the number of times the response was copied into another stream.</summary>
        public int CopyCalls { get; private set; }

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
            BytesRead += read;
            return read;
        }

        /// <inheritdoc/>
        public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            CopyCalls++;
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
