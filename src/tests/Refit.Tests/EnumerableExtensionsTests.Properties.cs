// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks bounded inspection of single-pass sequences.</summary>
public sealed class EnumerableExtensionsTests
{
    /// <summary>Verifies peeking reads no more than two elements and yields a value only for a singleton.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task TryGetSingle_VaryingLengths_MatchesTwoElementPrefix() =>
        Gen.Int.Array[0, 10].SampleAsync(static async values =>
        {
            var read = 0;
            var kind = Inspect().TryGetSingle(out var item);
            var count = Math.Min(values.Length, (int)EnumerablePeek.Many);

            await Assert.That(kind).IsEqualTo((EnumerablePeek)count);
            await Assert.That(item).IsEqualTo(count == 1 ? values[0] : default);
            await Assert.That(read).IsEqualTo(count);

            IEnumerable<int> Inspect()
            {
                foreach (var value in values)
                {
                    read++;
                    yield return value;
                }
            }
        });
}
