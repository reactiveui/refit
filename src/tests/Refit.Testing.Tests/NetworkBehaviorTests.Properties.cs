// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks repeatable network schedules and the delay window.</summary>
public sealed partial class NetworkBehaviorTests
{
    /// <summary>Verifies identical seeds reproduce delay and failure sequences within the configured bounds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task NetworkSchedule_SameSeed_IsRepeatableAndBounded() =>
        Gen.Select(Gen.Int, Gen.Int[0, 1_000], Gen.Double[0, 2], Gen.Double[0, 1]).SampleAsync(static async (seed, milliseconds, variance, failure) =>
        {
            var delay = TimeSpan.FromMilliseconds(milliseconds);
            var left = new NetworkBehavior(seed) { Delay = delay, Variance = variance, FailurePercent = failure };
            var right = new NetworkBehavior(seed) { Delay = delay, Variance = variance, FailurePercent = failure };
            var lower = TimeSpan.FromMilliseconds(milliseconds * Math.Max(0, 1 - variance));
            var upper = TimeSpan.FromMilliseconds(milliseconds * (1 + variance));
            foreach (var endpoint in new[] { 0D, failure, 1D })
            {
                left.FailurePercent = endpoint;
                right.FailurePercent = endpoint;
                var sample = left.NextDelay();
                var fails = left.NextIsFailure();

                await Assert.That(sample).IsEqualTo(right.NextDelay());
                await Assert.That(fails).IsEqualTo(right.NextIsFailure());
                await Assert.That(sample >= lower && sample <= upper).IsTrue();
                if (endpoint is 0 or 1)
                {
                    await Assert.That(fails).IsEqualTo(endpoint > 0);
                }
            }
        });
}
