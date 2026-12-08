// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace Refit;

/// <summary>Limits the bytes in each JSON line, server-sent event or top-level JSON array element before the parser buffers them.</summary>
/// <param name="inner">The response stream, owned by the caller.</param>
/// <param name="format">The response framing.</param>
/// <param name="maxBytes">The maximum bytes per frame.</param>
internal sealed class FramedResponseStream(Stream inner, StreamingContentFormat format, int maxBytes) : Stream
{
    /// <summary>The bytes counted in the current frame.</summary>
    private int _frameBytes;

    /// <summary>The JSON array or object nesting depth; the top-level array's elements sit at depth 1.</summary>
    private int _jsonDepth;

    /// <summary>Whether the JSON scanner is inside a string.</summary>
    private bool _jsonInString;

    /// <summary>Whether the previous JSON string byte was an unescaped backslash.</summary>
    private bool _jsonEscape;

    /// <summary>Whether the previous byte was a carriage return.</summary>
    private bool _previousCarriageReturn;

    /// <summary>Whether the current SSE line has bytes other than the line ending.</summary>
    private bool _sseLineHasContent;

    /// <summary>The SSE preamble bytes seen so far, or -1 after the preamble has been resolved.</summary>
    private int _ssePreambleBytes;

    /// <summary>Whether an oversized frame has been encountered.</summary>
    private bool _limitExceeded;

    /// <inheritdoc/>
    public override bool CanRead => inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

#if NET6_0_OR_GREATER
    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        ThrowIfLimitExceeded();
        var read = inner.Read(buffer);
        return Inspect(buffer[..read], !buffer.IsEmpty);
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ThrowIfLimitExceeded();
        var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        return Inspect(buffer.Span[..read], !buffer.IsEmpty);
    }
#else
    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ThrowIfLimitExceeded();
        var read = inner.Read(buffer, offset, count);
        return Inspect(new(buffer, offset, read), count != 0);
    }

    /// <inheritdoc/>
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ThrowIfLimitExceeded();
        var read = await inner.ReadAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false);
        return Inspect(new(buffer, offset, read), count != 0);
    }
#endif

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <summary>Returns the acceptable prefix of a read, deferring any limit error until it is consumed.</summary>
    /// <param name="bytes">The bytes read from the response.</param>
    /// <param name="requestedData">Whether the read requested any bytes.</param>
    /// <returns>The number of bytes to forward.</returns>
    private int Inspect(ReadOnlySpan<byte> bytes, bool requestedData)
    {
        if (requestedData && bytes.IsEmpty && format == StreamingContentFormat.ServerSentEvents && _ssePreambleBytes > maxBytes)
        {
            _limitExceeded = true;
            throw CreateLimitException();
        }

        for (var index = 0; index < bytes.Length; index++)
        {
            var accepted = format switch
            {
                StreamingContentFormat.JsonLines => AcceptJsonLineByte(bytes[index]),
                StreamingContentFormat.JsonArray => AcceptJsonArrayByte(bytes[index]),
                _ => AcceptSseByte(bytes[index]),
            };
            if (accepted)
            {
                continue;
            }

            _limitExceeded = true;
            return index == 0 ? throw CreateLimitException() : index;
        }

        return bytes.Length;
    }

    /// <summary>Counts JSON line bytes, treating CR as part of a line ending only before LF or at EOF.</summary>
    /// <param name="value">The byte to inspect.</param>
    /// <returns>Whether the byte fits in the frame.</returns>
    private bool AcceptJsonLineByte(byte value)
    {
        var previousCarriageReturn = _previousCarriageReturn;
        _previousCarriageReturn = value == '\r';
        if (value == '\n')
        {
            _frameBytes = 0;
            return true;
        }

        return (!previousCarriageReturn || CountFrameByte()) && (value == '\r' || CountFrameByte());
    }

    /// <summary>Counts the bytes of each top-level JSON array element, resetting at the array's brackets and its own commas.</summary>
    /// <param name="value">The byte to inspect.</param>
    /// <returns>Whether the byte fits in the element.</returns>
    /// <remarks>
    /// Only strings, escapes and nesting are tracked, which is enough to find element boundaries without parsing.
    /// Malformed JSON still reaches the serializer, which reports it.
    /// </remarks>
    private bool AcceptJsonArrayByte(byte value)
    {
        if (_jsonInString)
        {
            AdvanceJsonString(value);
            return CountFrameByte();
        }

        return IsJsonArrayBoundary(value) ? ResetFrame() : CountFrameByte();
    }

    /// <summary>Tracks escapes and the closing quote of a JSON string.</summary>
    /// <param name="value">A byte inside a string.</param>
    private void AdvanceJsonString(byte value)
    {
        if (_jsonEscape)
        {
            _jsonEscape = false;
            return;
        }

        _jsonEscape = value == '\\';
        _jsonInString = value != '"';
    }

    /// <summary>Tracks nesting and string starts for a byte outside a string.</summary>
    /// <param name="value">A byte outside a string.</param>
    /// <returns><see langword="true"/> for a bracket of the top-level array or a comma between its elements.</returns>
    private bool IsJsonArrayBoundary(byte value)
    {
        if (value is (byte)'[' or (byte)'{')
        {
            _jsonDepth++;
            return _jsonDepth == 1;
        }

        if (value is (byte)']' or (byte)'}' && _jsonDepth > 0)
        {
            _jsonDepth--;
            return _jsonDepth == 0;
        }

        _jsonInString = value == '"';
        return value == ',' && _jsonDepth == 1;
    }

    /// <summary>Starts a new frame at a JSON array boundary.</summary>
    /// <returns>Always <see langword="true"/>; a boundary byte is never counted.</returns>
    private bool ResetFrame()
    {
        _frameBytes = 0;
        return true;
    }

    /// <summary>Counts SSE field bytes and resets at an empty line.</summary>
    /// <param name="value">The byte to inspect.</param>
    /// <returns>Whether the byte fits in the event.</returns>
    private bool AcceptSseByte(byte value)
    {
        if (_ssePreambleBytes >= 0)
        {
            var preamble = "\uFEFF"u8;
            if (value == preamble[_ssePreambleBytes])
            {
                _ssePreambleBytes++;
                if (_ssePreambleBytes == preamble.Length)
                {
                    _ssePreambleBytes = -1;
                }

                return true;
            }

            _frameBytes = _ssePreambleBytes;
            _sseLineHasContent = _frameBytes != 0;
            _ssePreambleBytes = -1;
            if (_frameBytes > maxBytes)
            {
                return false;
            }
        }

        var isCrLf = value == '\n' && _previousCarriageReturn;
        _previousCarriageReturn = value == '\r';
        if (value is not ((byte)'\n' or (byte)'\r'))
        {
            _sseLineHasContent = true;
            return CountFrameByte();
        }

        if (!isCrLf && !_sseLineHasContent)
        {
            _frameBytes = 0;
        }

        _sseLineHasContent = false;
        return true;
    }

    /// <summary>Counts one byte if it fits in the current frame.</summary>
    /// <returns>Whether another byte fits.</returns>
    private bool CountFrameByte()
    {
        if (_frameBytes == maxBytes)
        {
            return false;
        }

        _frameBytes++;
        return true;
    }

    /// <summary>Throws if a frame exceeded the configured limit.</summary>
    /// <exception cref="InvalidDataException">The frame was too large.</exception>
    private void ThrowIfLimitExceeded()
    {
        if (_limitExceeded)
        {
            throw CreateLimitException();
        }
    }

    /// <summary>Creates the error for a frame larger than the configured limit.</summary>
    /// <returns>The frame-limit error.</returns>
    private InvalidDataException CreateLimitException() =>
        new($"The streaming response frame exceeds the configured limit of {maxBytes} bytes.");
}
