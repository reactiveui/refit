// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Net;
namespace Refit.Tests;

/// <summary>Content deserialization, truncation, and error-body reading tests for <see cref="ApiExceptionTests"/>.</summary>
public sealed partial class ApiExceptionTests
{
    /// <summary>Verifies the synchronous GetContentAs deserializes the buffered error body.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SyncGetContentAsDeserializesContent()
    {
        using var response = CreateErrorResponse(ValueJson);
        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            new());

        var model = ReadContentSynchronously(exception);

        await Assert.That(model?.Value).IsEqualTo(ExpectedValue);
    }

    /// <summary>Verifies the synchronous GetContentAs returns default when there is no body.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SyncGetContentAsReturnsDefaultWhenNoContent()
    {
        using var response = CreateErrorResponse(" ");
        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            new());

        await Assert.That(ReadContentSynchronously(exception)).IsNull();
    }

    /// <summary>Verifies TryGetContentAs returns the value inside an exception filter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SyncTryGetContentAsReturnsTrueAndValue()
    {
        using var response = CreateErrorResponse(ValueJson);
        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            new());

        var ok = exception.TryGetContentAs<ResponseModel>(out var model);

        await Assert.That(ok).IsTrue();
        await Assert.That(model?.Value).IsEqualTo(ExpectedValue);
    }

    /// <summary>Verifies TryGetContentAs returns false for missing or malformed content.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SyncTryGetContentAsReturnsFalseForMissingOrInvalidContent()
    {
        using var empty = CreateErrorResponse(" ");
        using var invalid = CreateErrorResponse("not json");
        var requestMessage = await Assert.That(empty.RequestMessage).IsNotNull();
        var emptyException = await ApiException.Create(requestMessage, HttpMethod.Get, empty, new());
        var requestMessage2 = await Assert.That(invalid.RequestMessage).IsNotNull();
        var invalidException = await ApiException.Create(requestMessage2, HttpMethod.Get, invalid, new());

        await Assert.That(emptyException.TryGetContentAs<ResponseModel>(out var missing)).IsFalse();
        await Assert.That(missing).IsNull();
        await Assert.That(invalidException.TryGetContentAs<ResponseModel>(out var broken)).IsFalse();
        await Assert.That(broken).IsNull();
    }

    /// <summary>Verifies the synchronous helpers behave when the serializer lacks sync support.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SyncGetContentAsWithoutSyncSerializerSupport()
    {
        using var response = CreateErrorResponse(ValueJson);
        var settings = new RefitSettings(new AsyncOnlySerializer());
        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            settings);

        await Assert.That(exception.TryGetContentAs<ResponseModel>(out _)).IsFalse();
        await Assert.That(exception.GetContentAs<ResponseModel>)
            .ThrowsExactly<NotSupportedException>();
    }

    /// <summary>Verifies the error body is truncated to the configured maximum length.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MaxExceptionContentLengthTruncatesErrorBody()
    {
        using var response = CreateErrorResponse(new('a', LongBodyLength));
        var settings = new RefitSettings { MaxExceptionContentLength = MaxContentLength };

        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            settings);

        await Assert.That(exception.Content?.Length).IsEqualTo(MaxContentLength);
    }

    /// <summary>Verifies a higher limit or an opt-out leaves the error body intact.</summary>
    /// <param name="disableLimit">Whether to disable the character limit instead of raising it.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MaxExceptionContentLengthOverrideReadsFullBody(bool disableLimit)
    {
        const int largeBodyLength = 100_000;
        using var response = CreateErrorResponse(new('a', largeBodyLength));

        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            new() { MaxExceptionContentLength = disableLimit ? null : largeBodyLength });

        await Assert.That(exception.Content?.Length).IsEqualTo(largeBodyLength);
    }

    /// <summary>Verifies the default limit captures only the leading characters of a large error body.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DefaultMaxExceptionContentLengthCapsTheBody()
    {
        const int expectedLimit = 65_536;
        using var response = CreateErrorResponse(new('a', expectedLimit + 1));
        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(requestMessage, HttpMethod.Get, response, new());

        await Assert.That(exception.Content?.Length).IsEqualTo(expectedLimit);
    }

    /// <summary>Verifies a zero maximum length yields an empty error body.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MaxExceptionContentLengthZeroReturnsEmptyContent()
    {
        const int bodyLength = 100;
        using var response = CreateErrorResponse(new('a', bodyLength));
        var settings = new RefitSettings { MaxExceptionContentLength = 0 };

        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            settings);

        await Assert.That(exception.Content).IsEqualTo(string.Empty);
    }

    /// <summary>Verifies a maximum length larger than the body reads the entire body and stops at end of stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MaxExceptionContentLengthLargerThanBodyReadsEntireBody()
    {
        const int bodyLength = 10;
        using var response = CreateErrorResponse(new('a', bodyLength));
        var settings = new RefitSettings { MaxExceptionContentLength = LongBodyLength };

        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            settings);

        await Assert.That(exception.Content?.Length).IsEqualTo(bodyLength);
    }

    /// <summary>Verifies the error body is still read when the response carries no content type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateReadsContentWhenContentTypeMissing()
    {
        using var response = CreateErrorResponse("{\"Value\":1}");
        response.Content.Headers.ContentType = null;

        var requestMessage = await Assert.That(response.RequestMessage).IsNotNull();
        var exception = await ApiException.Create(
            requestMessage,
            HttpMethod.Get,
            response,
            new());

        await Assert.That(exception).IsTypeOf<ApiException>();
        await Assert.That(exception.Content).IsEqualTo("{\"Value\":1}");
    }

    /// <summary>Verifies the error body is read when the content read genuinely suspends asynchronously.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateReadsContentThatCompletesAsynchronously()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.BadRequest) { RequestMessage = new(HttpMethod.Get, ExampleUri), Content = new AsyncReadContent("{\"Value\":7}"), };

        var exception = await ApiException.Create(
            response.RequestMessage,
            HttpMethod.Get,
            response,
            new());

        await Assert.That(exception.Content).IsEqualTo("{\"Value\":7}");
    }

    /// <summary>Verifies error capture can read the leading bytes after a serializer advanced the stream.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadContentCappedAsync_AdvancedStream_RewindsToCaptureThePrefix(CancellationToken cancellationToken)
    {
        const string expected = "prefix";
        using var content = new ByteArrayContent("prefix and suffix"u8.ToArray());
        var stream = await content.ReadAsStreamAsync(cancellationToken);
        stream.Position = expected.Length;

        var captured = await ApiException.ReadContentCappedAsync(content, expected.Length, cancellationToken, rewind: true);

        await Assert.That(captured).IsEqualTo(expected);
    }

    /// <summary>Verifies error capture reads a forward-only stream where it is, since it cannot rewind it.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadContentCappedAsync_ForwardOnlyStream_ReadsFromTheCurrentPosition(CancellationToken cancellationToken)
    {
        const string expected = "prefix";
        using var content = new StreamContent(new ForwardOnlyStream("prefix and suffix"u8.ToArray()));

        var captured = await ApiException.ReadContentCappedAsync(content, expected.Length, cancellationToken, rewind: true);

        await Assert.That(captured).IsEqualTo(expected);
    }

    /// <summary>Verifies a failure while recovering the buffered prefix surfaces instead of being hidden.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadContentCappedAsync_PrefixCopyFails_PropagatesTheFailure(CancellationToken cancellationToken)
    {
        using var content = new ClosedBufferContent();

        // HttpContent.CopyToAsync wraps the IOException from the content.
        var failure = await Assert.That(async () => await ApiException.ReadContentCappedAsync(content, 1, cancellationToken, rewind: true))
            .ThrowsExactly<HttpRequestException>();
        await Assert.That(failure?.InnerException).IsTypeOf<IOException>();
    }

    /// <summary>Exercises the synchronous content API independently of async factory setup.</summary>
    /// <param name="exception">The buffered HTTP exception.</param>
    /// <returns>The response model read by the synchronous API, or null when content is absent.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ResponseModel? ReadContentSynchronously(ApiException exception) => exception.GetContentAs<ResponseModel>();

    /// <summary>Content whose read genuinely suspends, forcing the asynchronous completion path when the exception reads the body.</summary>
    private sealed class AsyncReadContent : HttpContent
    {
        /// <summary>The UTF-8 payload bytes.</summary>
        private readonly byte[] _payload;

        /// <summary>Initializes a new instance of the <see cref="AsyncReadContent"/> class.</summary>
        /// <param name="payload">The string payload.</param>
        public AsyncReadContent(string payload) => _payload = System.Text.Encoding.UTF8.GetBytes(payload);

        /// <inheritdoc />
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await Task.Yield();
            await stream.WriteAsync(_payload.AsMemory()).ConfigureAwait(false);
        }

        /// <inheritdoc />
        protected override bool TryComputeLength(out long length)
        {
            length = _payload.Length;
            return true;
        }
    }

    /// <summary>A readable stream that cannot seek, like a network response body.</summary>
    /// <param name="bytes">The body bytes.</param>
    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        /// <inheritdoc />
        public override bool CanSeek => false;
    }

    /// <summary>A read stream that reports itself closed, as one is after a serializer disposes it.</summary>
    private sealed class ClosedStream : MemoryStream
    {
        /// <inheritdoc />
        public override bool CanRead => false;

        /// <inheritdoc />
        public override bool CanSeek => false;
    }

    /// <summary>Content whose read stream a serializer has already disposed and whose buffer can no longer be copied.</summary>
    private sealed class ClosedBufferContent : HttpContent
    {
        /// <inheritdoc />
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            Task.FromException(new IOException("The response buffer is no longer available."));

        /// <inheritdoc />
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new ClosedStream());

        /// <inheritdoc />
        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>A serializer that only supports asynchronous deserialization (no sync capability).</summary>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Mirrors the explicit type parameters of the wrapped IHttpContentSerializer contract.")]
    private sealed class AsyncOnlySerializer : IHttpContentSerializer
    {
        /// <summary>The wrapped serializer that does the real work.</summary>
        private readonly SystemTextJsonContentSerializer _inner = new();

        /// <inheritdoc />
        public HttpContent ToHttpContent<T>(T item) => _inner.ToHttpContent(item);

        /// <inheritdoc />
        public Task<T?> FromHttpContentAsync<T>(HttpContent content, CancellationToken cancellationToken = default) =>
            _inner.FromHttpContentAsync<T>(content, cancellationToken);
    }
}
