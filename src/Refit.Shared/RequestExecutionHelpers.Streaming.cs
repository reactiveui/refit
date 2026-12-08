// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit;

/// <summary>Streaming send and framing helpers for the shared request execution pipeline.</summary>
internal static partial class RequestExecutionHelpers
{
    /// <summary>Sends the request and streams its body, throwing on HTTP errors and disposing the request when done.</summary>
    /// <typeparam name="T">The element type yielded to the caller.</typeparam>
    /// <param name="client">The HTTP client to send with.</param>
    /// <param name="request">The request message; disposed when streaming completes.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="streamingSerializer">The streaming-capable content serializer.</param>
    /// <param name="applyAuthorizationHeader">Whether to apply the configured authorization getter before sending.</param>
    /// <param name="timeoutSource">The per-call timeout source to dispose when streaming completes, or null when no timeout was applied.</param>
    /// <param name="cancellationToken">A token to cancel streaming.</param>
    /// <returns>An asynchronous sequence of deserialized elements.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by generated and reflection callers.")]
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] // async-iterator dispose-mode epilogue: the compiler-generated <>w__disposeMode false-edge cannot be exercised or removed.
    internal static async IAsyncEnumerable<T?> StreamResponseIteratorAsync<T>(
        HttpClient client,
        HttpRequestMessage request,
        RefitSettings settings,
        IStreamingContentSerializer streamingSerializer,
        bool applyAuthorizationHeader,
        CancellationTokenSource? timeoutSource,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            using (request)
            {
                if (applyAuthorizationHeader)
                {
                    await AddAuthorizationHeaderFromGetterAsync(request, settings, cancellationToken)
                        .ConfigureAwait(false);
                }

                using var response = await client
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                var exception = await settings.Exceptions
                    .CreateExceptionAsync(response, cancellationToken)
                    .ConfigureAwait(false);
                if (exception is not null)
                {
                    throw exception;
                }

                var content = EnsureResponseContent(response);
                var format = DetectStreamingFormat(content);

#if NET6_0_OR_GREATER
                var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    using var framingStream = CreateFramingStream(stream, format, settings, cancellationToken);
                    await foreach (var item in ReadStream<T>(streamingSerializer, settings, request, framingStream ?? stream, format, cancellationToken)
                        .ConfigureAwait(false))
                    {
                        yield return item;
                    }
                }
#else
                using var stream = await content.ReadAsStreamAsync().ConfigureAwait(false);
                using var framingStream = CreateFramingStream(stream, format, settings, cancellationToken);
                await foreach (var item in ReadStream<T>(streamingSerializer, settings, request, framingStream ?? stream, format, cancellationToken)
                    .ConfigureAwait(false))
                {
                    yield return item;
                }
#endif
            }
        }
        finally
        {
            timeoutSource?.Dispose();
        }
    }

    /// <summary>Reads the framed response stream, with explicit JSON type metadata when the caller supplied it for the request.</summary>
    /// <typeparam name="T">The element type to deserialize.</typeparam>
    /// <param name="streamingSerializer">The serializer that reads framed streams.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="request">The request message, which can carry explicit JSON type metadata for the reply.</param>
    /// <param name="stream">The response body stream.</param>
    /// <param name="format">The framing of the stream.</param>
    /// <param name="cancellationToken">A token to cancel enumeration.</param>
    /// <returns>An asynchronous sequence of deserialized elements.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by generated and reflection callers.")]
    internal static IAsyncEnumerable<T?> ReadStream<T>(
        IStreamingContentSerializer streamingSerializer,
        RefitSettings settings,
        HttpRequestMessage request,
        Stream stream,
        StreamingContentFormat format,
        CancellationToken cancellationToken)
    {
#if NET8_0_OR_GREATER
        if (RequestJsonTypeInfo.Get<T>(request) is { } typeInfo)
        {
            return RequestSerialization.RequireJsonTypeInfoSerializer(settings)
                .DeserializeStreamAsync(stream, format, typeInfo, cancellationToken);
        }
#endif
        _ = settings;
        _ = request;
        return streamingSerializer.DeserializeStreamAsync<T>(stream, format, cancellationToken);
    }

    /// <summary>Chooses the streaming frame format from the response content type.</summary>
    /// <param name="content">The response content whose media type is inspected.</param>
    /// <returns>The detected streaming format.</returns>
    internal static StreamingContentFormat DetectStreamingFormat(HttpContent content)
    {
        var mediaType = content.Headers.ContentType?.MediaType;
        if (string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase))
        {
            return StreamingContentFormat.ServerSentEvents;
        }

        return string.Equals(mediaType, "application/jsonl", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mediaType, "application/x-ndjson", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mediaType, "application/x-jsonlines", StringComparison.OrdinalIgnoreCase)
            ? StreamingContentFormat.JsonLines
            : StreamingContentFormat.JsonArray;
    }

    /// <summary>Creates a frame-counting stream for formats that buffer one remote frame at a time.</summary>
    /// <param name="stream">The unbuffered response stream.</param>
    /// <param name="format">The detected streaming format.</param>
    /// <param name="settings">The Refit settings containing the frame limit.</param>
    /// <param name="cancellationToken">The effective request cancellation token.</param>
    /// <returns>A frame-counting wrapper, or <see langword="null"/> for JSON arrays or an explicit opt-out.</returns>
    internal static FramingReadStream? CreateFramingStream(
        Stream stream,
        StreamingContentFormat format,
        RefitSettings settings,
        CancellationToken cancellationToken) =>
        format != StreamingContentFormat.JsonArray
        && settings.MaxStreamingFrameLength is { } maxFrameLength
            ? new FramingReadStream(stream, format, maxFrameLength, cancellationToken)
            : null;
}
