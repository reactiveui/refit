// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;

namespace Refit.Tests;

/// <summary>Checks the response body deadline and the JSON array element limit through the generated client runtime.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>The size of a JSON array element that only an unlimited frame size lets through.</summary>
    private const int LargeElementLength = 4096;

    /// <summary>The bytes a JSON string element adds around its text: the two quotes.</summary>
    private const int JsonStringQuoteLength = 2;

    /// <summary>How many short deadlines the delayed stream waits before its first bytes arrive.</summary>
    private const int DelayedStreamDeadlines = 4;

    /// <summary>Fails a test that waits this long, so a body read that ignores its deadline fails instead of hanging the run.</summary>
    private const int HangTimeoutMilliseconds = 30_000;

    /// <summary>A body deadline short enough to keep the tests fast.</summary>
    private static readonly TimeSpan ShortBodyDeadline = TimeSpan.FromMilliseconds(50);

    /// <summary>Verifies a success body that never finishes fails with a timeout once the deadline passes.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [TUnit.Core.Timeout(HangTimeoutMilliseconds)]
    public async Task SendAsync_StalledBody_TimesOutAfterTheBodyDeadline(CancellationToken cancellationToken)
    {
        using var handler = CreateStalledBodyHandler(HttpStatusCode.OK);
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = new RefitSettings { ResponseBodyTimeout = ShortBodyDeadline };

        var exception = await Assert.That(
                async () => await GeneratedRequestRunner.SendAsync<GeneratedResult, GeneratedResult>(client, request, settings, false, true, false, cancellationToken))
            .ThrowsExactly<TaskCanceledException>();
        await Assert.That(exception?.InnerException).IsTypeOf<TimeoutException>();
    }

    /// <summary>Verifies an <see cref="ApiResponse{T}"/> call reports the deadline instead of hiding it as a deserialization error.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [TUnit.Core.Timeout(HangTimeoutMilliseconds)]
    public async Task SendAsync_StalledApiResponseBody_TimesOutAfterTheBodyDeadline(CancellationToken cancellationToken)
    {
        using var handler = CreateStalledBodyHandler(HttpStatusCode.OK);
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = new RefitSettings { ResponseBodyTimeout = ShortBodyDeadline };

        var exception = await Assert.That(
                async () => await GeneratedRequestRunner.SendAsync<ApiResponse<GeneratedResult>, GeneratedResult>(client, request, settings, true, true, false, cancellationToken))
            .ThrowsExactly<TaskCanceledException>();
        await Assert.That(exception?.InnerException).IsTypeOf<TimeoutException>();
    }

    /// <summary>Verifies capturing an error body that never finishes is bounded too, including for calls with no result.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [TUnit.Core.Timeout(HangTimeoutMilliseconds)]
    public async Task SendVoidAsync_StalledErrorBody_TimesOutAfterTheBodyDeadline(CancellationToken cancellationToken)
    {
        using var handler = CreateStalledBodyHandler(HttpStatusCode.BadRequest);
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = new RefitSettings { ResponseBodyTimeout = ShortBodyDeadline };

        var exception = await Assert.That(async () => await GeneratedRequestRunner.SendVoidAsync(client, request, settings, false, cancellationToken))
            .ThrowsExactly<TaskCanceledException>();
        await Assert.That(exception?.InnerException).IsTypeOf<TimeoutException>();
    }

    /// <summary>Verifies the caller's own cancellation is still reported as a cancellation, not as a body timeout.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [TUnit.Core.Timeout(HangTimeoutMilliseconds)]
    public async Task SendAsync_CallerCancelsDuringBody_IsNotReportedAsTimeout(CancellationToken cancellationToken)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var handler = CreateStalledBodyHandler(HttpStatusCode.OK);
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        source.CancelAfter(ShortBodyDeadline);

        var exception = await Assert.That(
                async () => await GeneratedRequestRunner.SendAsync<GeneratedResult, GeneratedResult>(client, request, new() { ResponseBodyTimeout = null }, false, true, false, source.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(exception?.InnerException).IsNull();
    }

    /// <summary>Verifies a stream result is handed to the caller without waiting for, or limiting, its body.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [TUnit.Core.Timeout(HangTimeoutMilliseconds)]
    public async Task SendAsync_StreamResult_IsNotLimitedByTheBodyDeadline(CancellationToken cancellationToken)
    {
        const string body = "late";
        using var handler = new CapturingHandler(
            static (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new DelayedResponseStream([.. "late"u8])) }));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = new RefitSettings { ResponseBodyTimeout = ShortBodyDeadline };

        await using var stream = await Assert.That(await GeneratedRequestRunner.SendAsync<Stream, Stream>(client, request, settings, false, false, false, cancellationToken))
            .IsNotNull();
        using var reader = new StreamReader(stream);

        await Assert.That(await reader.ReadToEndAsync(cancellationToken)).IsEqualTo(body);
    }

    /// <summary>Verifies a JSON array stream yields the elements that fit and fails at the first element over the frame limit,
    /// with or without a JSON content type.</summary>
    /// <param name="contentType">The response content type, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [TUnit.Core.Timeout(HangTimeoutMilliseconds)]
    [Arguments("application/json")]
    [Arguments(null)]
    public async Task StreamAsync_JsonArrayElementOverLimit_ThrowsBeforeItIsDeserialized(string? contentType, CancellationToken cancellationToken)
    {
        const string first = "fits";
        using var handler = new CapturingHandler((_, _) =>
        {
            var content = new ByteArrayContent([.. """["fits","this element is longer than the limit"]"""u8]);
            content.Headers.ContentType = contentType is null ? null : new(contentType);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = new RefitSettings { MaxStreamingFrameLength = first.Length + JsonStringQuoteLength };

        await using var items = GeneratedRequestRunner.StreamAsync<string>(client, request, settings, CancellationToken.None, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);
        await Assert.That(await items.MoveNextAsync()).IsTrue();
        await Assert.That(items.Current).IsEqualTo(first);
        await Assert.That(async () => await items.MoveNextAsync()).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Verifies turning the frame limit off lets a JSON array element of any size through.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [TUnit.Core.Timeout(HangTimeoutMilliseconds)]
    public async Task StreamAsync_JsonArrayWithoutFrameLimit_ReadsLargeElements(CancellationToken cancellationToken)
    {
        var large = new string('x', LargeElementLength);
        using var handler = new CapturingHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"[\"{large}\"]", Encoding.UTF8, "application/json") }));
        using var client = CreateClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, RelativeResourcePath);
        var settings = new RefitSettings { MaxStreamingFrameLength = null };

        var items = new List<string?>();
        await foreach (var item in GeneratedRequestRunner.StreamAsync<string>(client, request, settings, CancellationToken.None, cancellationToken))
        {
            items.Add(item);
        }

        string?[] expected = [large];
        await Assert.That(items).IsEquivalentTo(expected);
    }

    /// <summary>Creates a handler whose response body never arrives until the read is cancelled.</summary>
    /// <param name="status">The response status.</param>
    /// <returns>The handler.</returns>
    private static CapturingHandler CreateStalledBodyHandler(HttpStatusCode status) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StreamContent(new StalledResponseStream()) }));

    /// <summary>A response stream whose reads wait until they are cancelled.</summary>
    private sealed class StalledResponseStream : MemoryStream
    {
        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    /// <summary>A response stream whose first read arrives after the short body deadline has passed.</summary>
    /// <param name="bytes">The response bytes.</param>
    private sealed class DelayedResponseStream(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <summary>Whether the delay has been served.</summary>
        private bool _delayed;

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_delayed)
            {
                _delayed = true;
                await Task.Delay(ShortBodyDeadline * DelayedStreamDeadlines, cancellationToken);
            }

            return await base.ReadAsync(buffer, cancellationToken);
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}
