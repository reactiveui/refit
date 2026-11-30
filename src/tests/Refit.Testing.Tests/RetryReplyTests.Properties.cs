// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks retry reply encodings through the real hint reader.</summary>
public partial class RetryReplyTests
{
    /// <summary>Verifies fractional delta seconds round up and absolute dates do not produce a past delay.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task After_GeneratedDelaysAndDates_RoundTripThroughHintReader(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[0, 100_000], Gen.Int[-100_000, 100_000], Gen.Bool).SampleAsync(async (milliseconds, seconds, absolute) =>
        {
            var now = DateTimeOffset.UnixEpoch;
            var reply = absolute ? RetryReply.After(now.AddSeconds(seconds)) : RetryReply.After(TimeSpan.FromMilliseconds(milliseconds));
            using var stub = new StubHttp { { Route.Get(Endpoint), reply } };
            using var client = HttpClientTestFactory.Create(stub);
            using var response = await client.GetAsync(new Uri(Endpoint), cancellationToken);
            var expected = absolute ? Math.Max(0, seconds) : Math.Ceiling(milliseconds / (double)TimeSpan.MillisecondsPerSecond);

            await Assert.That(RetryDelayProviders.RetryAfter(response, now, cancellationToken)).IsEqualTo(TimeSpan.FromSeconds(expected));
        });
}
