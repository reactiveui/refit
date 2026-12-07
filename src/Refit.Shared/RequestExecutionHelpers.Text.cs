// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace Refit;

/// <summary>Reads text responses directly from the response stream.</summary>
internal static partial class RequestExecutionHelpers
{
    /// <summary>Decodes the response as text without buffering a second copy of the body.</summary>
    /// <param name="content">The response content.</param>
    /// <param name="maxBytes">The byte limit, or null when unlimited.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The decoded text.</returns>
    private static async Task<string> ReadTextResponseAsync(
        HttpContent content,
        int? maxBytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDeclaredResponseTooLarge(content, maxBytes);
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#if NET8_0_OR_GREATER
        await using var streamScope = stream.ConfigureAwait(false);
#else
        using var streamScope = stream;
#endif
#if NET8_0_OR_GREATER
        var readStream = maxBytes is null ? stream : new TextResponseReadStream(stream, maxBytes, cancellationToken);
#else
        var readStream = new TextResponseReadStream(stream, maxBytes, cancellationToken);
#endif
        const int defaultReaderBufferSize = 1024;
        using var reader = new StreamReader(readStream, Encoding.UTF8, true, defaultReaderBufferSize, leaveOpen: true);
#if NET8_0_OR_GREATER
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
#else
        return await reader.ReadToEndAsync().ConfigureAwait(false);
#endif
    }

    /// <summary>Limits reads from the stream that backs the text decoder.</summary>
    /// <param name="stream">The stream owned by the caller.</param>
    /// <param name="maxBytes">The configured limit, or null when unlimited.</param>
    /// <param name="requestCancellationToken">The cancellation token used by legacy stream readers.</param>
    internal sealed class TextResponseReadStream(Stream stream, int? maxBytes, CancellationToken requestCancellationToken) : DelegatingStream(stream, ownsInnerStream: false)
    {
        /// <summary>The configured limit, used when reporting an oversized response.</summary>
        private readonly int _maxBytes = maxBytes.GetValueOrDefault();

        /// <summary>The bytes that can still be read without exceeding the limit.</summary>
        private int? _remainingBytes = maxBytes;

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            requestCancellationToken.ThrowIfCancellationRequested();
            return CountRead(InnerStream.Read(buffer, offset, LimitRead(count)));
        }

        /// <inheritdoc/>
        public override int ReadByte()
        {
            requestCancellationToken.ThrowIfCancellationRequested();
            var value = InnerStream.ReadByte();
            if (value >= 0)
            {
                _ = CountRead(1);
            }

            return value;
        }

#if NET6_0_OR_GREATER
        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            CountRead(await InnerStream.ReadAsync(
                buffer[..LimitRead(buffer.Length)],
                cancellationToken.CanBeCanceled ? cancellationToken : requestCancellationToken).ConfigureAwait(false));
#else
        /// <inheritdoc/>
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            CountRead(await InnerStream.ReadAsync(
                buffer,
                offset,
                LimitRead(count),
                cancellationToken.CanBeCanceled ? cancellationToken : requestCancellationToken).ConfigureAwait(false));
#endif

        /// <summary>Limits read-ahead to the one byte needed to distinguish an exact fit from a larger body.</summary>
        /// <param name="count">The requested read size.</param>
        /// <returns>The largest permitted read size.</returns>
        private int LimitRead(int count) =>
            _remainingBytes is { } remaining && count > remaining ? remaining + 1 : count;

        /// <summary>Counts bytes read and rejects a body larger than the limit.</summary>
        /// <param name="count">The actual read size.</param>
        /// <returns>The number of bytes read.</returns>
        /// <exception cref="HttpRequestException">The read exceeded the limit.</exception>
        private int CountRead(int count)
        {
            if (_remainingBytes is { } remaining)
            {
                if (count > remaining)
                {
                    throw CreateResponseBufferLimitException(_maxBytes);
                }

                _remainingBytes = remaining - count;
            }

            return count;
        }
    }
}
