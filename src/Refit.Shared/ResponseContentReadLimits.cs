// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace Refit;

/// <summary>Raised when remote response data exceeds a configured materialization or frame boundary.</summary>
/// <param name="scope">The protected response scope.</param>
/// <param name="maxBytes">The configured maximum byte count.</param>
[SuppressMessage(
    "Design",
    "SST1488:Exception types should declare the standard constructors",
    Justification = "Internal boundary exception always requires the configured limit and protected response scope.")]
internal sealed class ResponseContentLimitExceededException(string scope, long maxBytes)
    : IOException($"The {scope} exceeded the configured limit of {maxBytes} bytes.");

/// <summary>
/// Wraps response content so buffering and serializer reads cannot consume more than a configured number of bytes.
/// </summary>
internal sealed class BoundedResponseContent : HttpContent
{
    /// <summary>The fixed-size transfer buffer used while bounding the remote stream.</summary>
    private const int CopyBufferSize = 81920;

    /// <summary>The original response content.</summary>
    private readonly HttpContent _inner;

    /// <summary>The maximum number of response bytes to copy.</summary>
    private readonly long _maxBytes;

    /// <summary>The effective request token, retained for legacy HttpContent APIs that do not accept one.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>Initializes bounded content and rejects a declared oversized body before reading it.</summary>
    /// <param name="inner">The original response content.</param>
    /// <param name="maxBytes">The maximum number of bytes to copy.</param>
    /// <param name="cancellationToken">The effective request cancellation token.</param>
    internal BoundedResponseContent(
        HttpContent inner,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        _inner = inner;
        _maxBytes = maxBytes;
        _cancellationToken = cancellationToken;

        if (inner.Headers.ContentLength is { } contentLength && contentLength > maxBytes)
        {
            throw new ResponseContentLimitExceededException("response content", maxBytes);
        }

        foreach (var header in inner.Headers)
        {
            _ = Headers.TryAddWithoutValidation(header.Key, header.Value);
        }
    }

    /// <inheritdoc/>
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        _ = context;
        var source = await _inner
            .ReadAsStreamAsync(_cancellationToken)
            .ConfigureAwait(false);
        using var sourceScope = new CancellationAwareReadStream(source, _cancellationToken);
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);
        try
        {
            long total = 0;
            while (true)
            {
                var remaining = _maxBytes - total;
                var requested = remaining >= buffer.Length
                    ? buffer.Length
                    : checked((int)remaining + 1);
                var read = await sourceScope
                    .ReadAsync(buffer, 0, requested, _cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                {
                    return;
                }

                if (read > remaining)
                {
                    throw new ResponseContentLimitExceededException("response content", _maxBytes);
                }

                await stream
                    .WriteAsync(buffer, 0, read, _cancellationToken)
                    .ConfigureAwait(false);
                total += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        if (_inner.Headers.ContentLength is { } contentLength)
        {
            length = contentLength;
            return true;
        }

        length = -1;
        return false;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Forces legacy tokenless readers to use the effective request cancellation token.</summary>
/// <param name="innerStream">The response stream to wrap.</param>
/// <param name="cancellationToken">The effective request cancellation token.</param>
internal sealed class CancellationAwareReadStream(
    Stream innerStream,
    CancellationToken cancellationToken)
    : DelegatingStream(innerStream)
{
    /// <summary>Selects the request token when it can cancel, otherwise preserving the operation token.</summary>
    /// <param name="operationToken">The token supplied by the immediate reader.</param>
    /// <returns>The token to pass to the underlying stream.</returns>
    private CancellationToken EffectiveToken(CancellationToken operationToken) =>
        cancellationToken.CanBeCanceled ? cancellationToken : operationToken;

    /// <inheritdoc/>
    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken operationToken) =>
        InnerStream.ReadAsync(buffer, offset, count, EffectiveToken(operationToken));

#if NET6_0_OR_GREATER
    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken operationToken = default) =>
        InnerStream.ReadAsync(buffer, EffectiveToken(operationToken));
#endif

    /// <inheritdoc/>
    public override Task CopyToAsync(
        Stream destination,
        int bufferSize,
        CancellationToken operationToken) =>
        InnerStream.CopyToAsync(destination, bufferSize, EffectiveToken(operationToken));
}

/// <summary>Counts bytes between JSON Lines or server-sent event boundaries while streaming.</summary>
internal sealed class FramingReadStream : DelegatingStream
{
    /// <summary>The fixed-size transfer buffer used by <see cref="CopyToAsync"/>.</summary>
    private const int CopyBufferSize = 81920;

    /// <summary>The framing syntax being counted.</summary>
    private readonly StreamingContentFormat _format;

    /// <summary>The maximum bytes allowed in one frame.</summary>
    private readonly long _maxFrameBytes;

    /// <summary>The effective request cancellation token.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The bytes observed since the last complete frame boundary.</summary>
    private long _frameBytes;

    /// <summary>Whether the current server-sent event line has non-terminator content.</summary>
    private bool _sseLineHasContent;

    /// <summary>Whether the prior server-sent event byte was a carriage-return line ending.</summary>
    private bool _ssePreviousWasCarriageReturn;

    /// <summary>Initializes a frame-counting stream.</summary>
    /// <param name="innerStream">The unbuffered response stream.</param>
    /// <param name="format">The response framing syntax.</param>
    /// <param name="maxFrameBytes">The maximum bytes allowed in one frame.</param>
    /// <param name="cancellationToken">The effective request cancellation token.</param>
    internal FramingReadStream(
        Stream innerStream,
        StreamingContentFormat format,
        long maxFrameBytes,
        CancellationToken cancellationToken)
        : base(innerStream, ownsInnerStream: false)
    {
        _format = format;
        _maxFrameBytes = maxFrameBytes;
        _cancellationToken = cancellationToken;
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = InnerStream.Read(buffer, offset, count);
        Scan(new ReadOnlySpan<byte>(buffer, offset, read));
        return read;
    }

    /// <inheritdoc/>
    public override async Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken)
    {
        var read = await InnerStream
            .ReadAsync(buffer, offset, count, EffectiveToken(cancellationToken))
            .ConfigureAwait(false);
        Scan(new ReadOnlySpan<byte>(buffer, offset, read));
        return read;
    }

#if NET6_0_OR_GREATER
    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default)
    {
        var read = await InnerStream
            .ReadAsync(buffer, EffectiveToken(cancellationToken))
            .ConfigureAwait(false);
        Scan(buffer, read);
        return read;
    }
#endif

    /// <inheritdoc/>
    public override int ReadByte()
    {
        var value = InnerStream.ReadByte();
        if (value >= 0)
        {
            ScanByte((byte)value);
        }

        return value;
    }

    /// <inheritdoc/>
    public override async Task CopyToAsync(
        Stream destination,
        int bufferSize,
        CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(Math.Min(bufferSize, CopyBufferSize));
        try
        {
            while (true)
            {
                var read = await ReadAsync(buffer, 0, buffer.Length, cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                {
                    return;
                }

                await destination
                    .WriteAsync(buffer, 0, read, EffectiveToken(cancellationToken))
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Selects the effective request token when it can cancel.</summary>
    /// <param name="operationToken">The token supplied by the immediate reader.</param>
    /// <returns>The token to pass to the underlying stream.</returns>
    private CancellationToken EffectiveToken(CancellationToken operationToken) =>
        _cancellationToken.CanBeCanceled ? _cancellationToken : operationToken;

#if NET6_0_OR_GREATER
    /// <summary>Scans the bytes returned through a memory-based asynchronous read.</summary>
    /// <param name="buffer">The buffer that was filled.</param>
    /// <param name="count">The number of bytes read.</param>
    private void Scan(Memory<byte> buffer, int count) => Scan(buffer.Span[..count]);
#endif

    /// <summary>Scans newly read bytes for frame boundaries and overflow.</summary>
    /// <param name="bytes">The bytes returned to the parser.</param>
    private void Scan(ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            ScanByte(value);
        }
    }

    /// <summary>Accounts for one byte according to the selected framing syntax.</summary>
    /// <param name="value">The byte read from the remote response.</param>
    private void ScanByte(byte value)
    {
        if (_format == StreamingContentFormat.JsonLines)
        {
            if (value == (byte)'\n')
            {
                _frameBytes = 0;
                return;
            }

            AddFrameByte();
            return;
        }

        if (_ssePreviousWasCarriageReturn)
        {
            _ssePreviousWasCarriageReturn = false;
            if (value == (byte)'\n')
            {
                return;
            }
        }

        if (value == (byte)'\r')
        {
            _frameBytes++;
            CompleteSseLine();
            _ssePreviousWasCarriageReturn = true;
            ThrowIfFrameTooLarge();
        }
        else if (value == (byte)'\n')
        {
            _frameBytes++;
            CompleteSseLine();
            ThrowIfFrameTooLarge();
        }
        else
        {
            AddFrameByte();
            _sseLineHasContent = true;
        }
    }

    /// <summary>Increments the current frame size and rejects an oversized frame.</summary>
    private void AddFrameByte()
    {
        _frameBytes++;
        ThrowIfFrameTooLarge();
    }

    /// <summary>Rejects the current frame after delimiter processing had an opportunity to reset it.</summary>
    private void ThrowIfFrameTooLarge()
    {
        if (_frameBytes > _maxFrameBytes)
        {
            throw new ResponseContentLimitExceededException("streaming frame", _maxFrameBytes);
        }
    }

    /// <summary>Completes an SSE line, resetting the byte count when the line terminates an event.</summary>
    private void CompleteSseLine()
    {
        if (!_sseLineHasContent)
        {
            _frameBytes = 0;
        }

        _sseLineHasContent = false;
    }
}
