// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Verifies the read-only stream that applies a frame limit before parsing.</summary>
public sealed class FramedResponseStreamTests
{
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
}
