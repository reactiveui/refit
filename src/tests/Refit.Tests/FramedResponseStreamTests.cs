// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Verifies the read-only stream that applies a frame limit before parsing.</summary>
public sealed class FramedResponseStreamTests
{
    /// <summary>The size in bytes of each element of <see cref="TwelveByteElements"/>.</summary>
    private const int ElementLength = 12;

    /// <summary>A frame limit smaller than the five-byte element nested in <c>[[1,2,3,4,5]]</c>.</summary>
    private const int NestedElementLimit = 5;

    /// <summary>A JSON array of three 12-byte elements whose strings and nested values hold brackets, commas and escaped quotes.</summary>
    private static readonly byte[] TwelveByteElements = [.. """[{"a":"],\""},[1,[2,{}],3], "x,y]\\\"z"]"""u8];

    /// <summary>Verifies a custom parser cannot seek or write through the framing stream.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task StreamContract_OnlySupportsReading()
    {
        await using var inner = new MemoryStream();
        await using var stream = new FramedResponseStream(inner, StreamingContentFormat.JsonLines, 0);

        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanSeek).IsFalse();
        await Assert.That(stream.CanWrite).IsFalse();
        await Assert.That(() => stream.Length).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => stream.Position).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => { stream.Position = 0; }).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => stream.Seek(0, SeekOrigin.Begin)).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => stream.Write([], 0, 0)).ThrowsExactly<NotSupportedException>();
        await Assert.That(stream.Flush).ThrowsNothing();
    }

    /// <summary>Verifies the array-based asynchronous read applies the same frame limit as the memory-based read.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadAsync_ArrayOverload_EnforcesTheFrameLimit(CancellationToken cancellationToken)
    {
        var firstLine = "x\n"u8.ToArray();
        await using var inner = new MemoryStream([.. firstLine, .. "yy\n"u8]);
        await using var stream = new FramedResponseStream(inner, StreamingContentFormat.JsonLines, 1);
        var buffer = new byte[firstLine.Length];

        // A method group reaches the array overload that older parsers call.
        Func<byte[], int, int, CancellationToken, Task<int>> readAsync = stream.ReadAsync;

        // "x\n" fits; "yy" returns the accepted "y" first and reports the oversized frame on the next read.
        await Assert.That(await readAsync(buffer, 0, buffer.Length, cancellationToken)).IsEqualTo(firstLine.Length);
        await Assert.That(await readAsync(buffer, 0, buffer.Length, cancellationToken)).IsEqualTo(1);
        await Assert.That(async () => await readAsync(buffer, 0, buffer.Length, cancellationToken)).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Verifies synchronous reads enforce the limit without rejecting frames ending in CRLF.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_CarriageReturns_OnlyIgnoresLineEndings()
    {
        var expected = "x\r\n"u8.ToArray();
        var input = "x\r\nx\ry"u8.ToArray();
        await using var inner = new MemoryStream(input);
        await using var stream = new FramedResponseStream(inner, StreamingContentFormat.JsonLines, 1);
        var buffer = new byte[expected.Length];

        await Assert.That(ReadIntoArray()).IsEqualTo(expected.Length);
        await Assert.That(buffer).IsEquivalentTo(expected);
        await Assert.That(stream.Read(buffer.AsSpan())).IsEqualTo("x\r"u8.Length);
        await Assert.That(ReadIntoArray).ThrowsExactly<InvalidDataException>();

        int ReadIntoArray() => stream.Read(buffer, 0, buffer.Length);
    }

    /// <summary>Verifies partial SSE preamble bytes count toward the limit unless the full BOM is present.</summary>
    /// <param name="endOfStream">Whether the partial preamble ends the stream instead of being followed by a non-BOM byte.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadAsync_IncompletePreamble_CountsTowardTheFrameLimit(bool endOfStream, CancellationToken cancellationToken)
    {
        var preamble = "\uFEFF"u8[..^1].ToArray();
        var input = endOfStream ? preamble : [.. preamble, (byte)'x'];
        await using var inner = new MemoryStream(input);
        await using var stream = new FramedResponseStream(inner, StreamingContentFormat.ServerSentEvents, 1);
        var buffer = new byte[preamble.Length];

        await Assert.That(await stream.ReadAsync(buffer, cancellationToken)).IsEqualTo(preamble.Length);
        await Assert.That(async () => await stream.ReadAsync(buffer, cancellationToken)).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Verifies each top-level JSON array element gets its own budget, so brackets, commas and quotes inside
    /// strings or nested values never start a new element.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadAsync_JsonArray_LimitsEachTopLevelElement(CancellationToken cancellationToken)
    {
        await using var inner = new MemoryStream(TwelveByteElements);
        await using var stream = new FramedResponseStream(inner, StreamingContentFormat.JsonArray, ElementLength);

        await Assert.That(await ReadAllAsync(stream, cancellationToken)).IsEquivalentTo(TwelveByteElements);
    }

    /// <summary>Verifies an element one byte over the limit fails before its bytes reach the deserializer.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadAsync_JsonArray_OversizedElementThrows(CancellationToken cancellationToken)
    {
        await using var inner = new MemoryStream(TwelveByteElements);
        await using var stream = new FramedResponseStream(inner, StreamingContentFormat.JsonArray, ElementLength - 1);

        await Assert.That(async () => await ReadAllAsync(stream, cancellationToken)).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Verifies a value nested deep inside one element counts against that element, not a new one.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadAsync_JsonArray_NestedCommasCountTowardTheElement(CancellationToken cancellationToken)
    {
        await using var inner = new MemoryStream([.. """[[1,2,3,4,5]]"""u8]);
        await using var stream = new FramedResponseStream(inner, StreamingContentFormat.JsonArray, NestedElementLimit);

        await Assert.That(async () => await ReadAllAsync(stream, cancellationToken)).ThrowsExactly<InvalidDataException>();
    }

    /// <summary>Reads a stream to its end in small chunks, so element boundaries fall across reads.</summary>
    /// <param name="stream">The stream to read.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>Every byte read.</returns>
    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        await using var output = new MemoryStream();
        var buffer = new byte[3];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) != 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return output.ToArray();
    }
}
