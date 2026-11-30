// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks incremental buffering stops before a write would exceed the limit.</summary>
public partial class RetryRequestContentBufferTests
{
    /// <summary>Verifies the first oversized write leaves the previously accepted body intact.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task WriteAsync_ChunkSequence_OnlyCommitsWholeWritesWithinLimit(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array[1, 8].Array[1, 12], Gen.Int[0, 30]).SampleAsync(async (chunks, limit) =>
        {
            await using var buffer = new RetryRequestContentBuffer(limit, cancellationToken);
            List<byte> committed = [];
            foreach (var chunk in chunks)
            {
                if (committed.Count + chunk.Length > limit)
                {
                    await Assert.That(async () => await buffer.WriteAsync(chunk, cancellationToken)).Throws<HttpRequestException>();
                    break;
                }

                await buffer.WriteAsync(chunk, cancellationToken);
                committed.AddRange(chunk);
            }

            await Assert.That(buffer.ToArray().SequenceEqual(committed)).IsTrue();
        });
}
