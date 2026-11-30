// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Refit.Buffers;

namespace Refit.Tests;

/// <summary>Checks that pooled writes and detached views agree with a byte-sequence model.</summary>
public partial class PooledBufferWriterTests
{
    /// <summary>Verifies detached streams expose each committed byte in order, across pool growth and read overloads.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DetachStream_GetMemoryAndSpanWrites_RoundTripsBytes(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Select(Gen.Byte.Array[0, 2_048], Gen.Bool).Array[0, 8], Gen.Int[1, 700]).SampleAsync(async (writes, chunk) =>
        {
            using var writer = new PooledBufferWriter();
            foreach (var (bytes, useMemory) in writes)
            {
                bytes.AsSpan().CopyTo(useMemory ? writer.GetMemory(bytes.Length).Span : writer.GetSpan(bytes.Length));
                writer.Advance(bytes.Length);
            }

            var free = writer.GetMemory().Length;
            await Assert.That(() => writer.Advance(free + 1)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => writer.Advance(-1)).Throws<ArgumentOutOfRangeException>();
            var expected = writes.SelectMany(static pair => pair.Item1).ToArray();
            await using var detached = writer.DetachStream();

            var actual = await ReadInChunksAsync(detached, chunk, cancellationToken);
            await Assert.That(actual.SequenceEqual(expected)).IsTrue();
            await Assert.That(detached.ReadByte()).IsEqualTo(-1);
            await Assert.That(() => detached.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
            await Assert.That(() => detached.SetLength(0)).Throws<NotSupportedException>();
            await Assert.That(() => detached.WriteByte(0)).Throws<NotSupportedException>();

            await detached.DisposeAsync();
            await Assert.That(detached.ReadByte).Throws<ObjectDisposedException>();
        });

    /// <summary>Reads the stream using each supported buffering shape.</summary>
    /// <param name="stream">The stream under test.</param>
    /// <param name="chunk">The maximum bytes per read.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>The concatenated bytes.</returns>
    private static async Task<byte[]> ReadInChunksAsync(Stream stream, int chunk, CancellationToken cancellationToken)
    {
        var buffer = new byte[chunk];
        await using var result = new MemoryStream();
        ReadPrefix(stream, buffer, result);
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) != 0)
        {
            result.Write(buffer.AsSpan(0, read));
        }

        return result.ToArray();
    }

    /// <summary>Exercises the synchronous paths of the in-memory stream before reading the remainder asynchronously.</summary>
    /// <param name="stream">The detached stream.</param>
    /// <param name="buffer">The scratch bytes.</param>
    /// <param name="result">The accumulated body bytes.</param>
    private static void ReadPrefix(Stream stream, byte[] buffer, MemoryStream result)
    {
        var first = stream.ReadByte();
        if (first >= 0)
        {
            result.WriteByte((byte)first);
        }

        var read = stream.Read(buffer, 0, buffer.Length);
        result.Write(buffer.AsSpan(0, read));
        read = stream.Read(buffer.AsSpan());
        result.Write(buffer.AsSpan(0, read));
    }
}
