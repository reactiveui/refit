// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks push serialization preserves bytes without taking ownership of caller-owned streams.</summary>
public sealed class PushStreamContentTests
{
    /// <summary>Verifies all callback bytes reach the destination and it stays open after disposal.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CopyToAsync_CallbackWrites_LeavesDestinationOpen(CancellationToken cancellationToken) =>
        Gen.Byte.Array[1, 64].SampleAsync(async bytes =>
        {
            await using var output = new MemoryStream();
            using (var content = new PushStreamContent(async (stream, _, _) =>
            {
                await using (stream)
                {
                    await stream.WriteAsync(bytes, cancellationToken);
                }
            }))
            {
                await using var wrapper = new NonDisposingStream(output);
                await content.CopyToAsync(wrapper, cancellationToken);
            }

            await Assert.That(output.ToArray().SequenceEqual(bytes)).IsTrue();
            await Assert.That(output.CanWrite).IsTrue();
        });
}
