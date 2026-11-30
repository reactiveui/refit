// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks that server retry hints respect their encoding and numeric bounds.</summary>
public partial class RetryDelayProvidersTests
{
    /// <summary>The untyped response header used to exercise each hint format.</summary>
    private const string PropertyHintHeader = "X-Retry-Hint";

    /// <summary>The last whole second representable as a UTC date.</summary>
    private const long LastUnixSecond = 253_402_300_799;

    /// <summary>Verifies arbitrary singleton hints never yield a negative interval, and duplicate hints are ignored.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReadHeader_ArbitraryText_IsNonnegativeOrAbsent(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Enum<RetryHeaderFormat>(), Gen.Char.Array[0, 40].Select(static chars => new string(chars)))
            .SampleAsync(async (format, text) =>
            {
                using var response = new HttpResponseMessage();
                _ = response.Headers.TryAddWithoutValidation(PropertyHintHeader, text);
                var delay = RetryDelayProviders.ReadHeader(response, PropertyHintHeader, format, DateTimeOffset.UnixEpoch, cancellationToken);

                await Assert.That(delay is null || delay >= TimeSpan.Zero).IsTrue();
                _ = response.Headers.TryAddWithoutValidation(PropertyHintHeader, "2");
                await Assert.That(RetryDelayProviders.ReadHeader(response, PropertyHintHeader, format, DateTimeOffset.UnixEpoch, cancellationToken)).IsNull();
            });

    /// <summary>Verifies exact tick conversion and rejection of overflow, internal spaces, and signs.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReadHeader_NumericHint_MatchesTickModel(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf(RetryHeaderFormat.Seconds, RetryHeaderFormat.Milliseconds), Gen.OneOf(Gen.Long[0, long.MaxValue], Gen.Long[0, int.MaxValue]), Gen.OneOf(string.Empty, "+", "-", "1 "))
            .SampleAsync(async (format, number, prefix) =>
            {
                var text = string.Concat(prefix, number.ToString(CultureInfo.InvariantCulture));
                var ticksPerUnit = format == RetryHeaderFormat.Seconds ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMillisecond;
                var ticks = (Int128)number * ticksPerUnit;
                var expected = prefix.Length == 0 && ticks <= long.MaxValue ? TimeSpan.FromTicks((long)ticks) : (TimeSpan?)null;
                using var response = new HttpResponseMessage();
                _ = response.Headers.TryAddWithoutValidation(PropertyHintHeader, text);

                await Assert.That(RetryDelayProviders.ReadHeader(response, PropertyHintHeader, format, DateTimeOffset.UnixEpoch, cancellationToken)).IsEqualTo(expected);
            });

    /// <summary>Verifies date hints measure the time remaining and never return a negative delay.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReadHeader_DateHint_MatchesDeadlineModel(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf(Gen.Long[0, LastUnixSecond], Gen.Long[LastUnixSecond, LastUnixSecond + 1]), Gen.Long[0, LastUnixSecond], Gen.Bool)
            .SampleAsync(async (seconds, nowSeconds, unix) =>
        {
            var now = DateTimeOffset.FromUnixTimeSeconds(nowSeconds);
            using var response = new HttpResponseMessage();
            var withinCalendar = seconds <= LastUnixSecond;
            var text = unix || !withinCalendar
                ? seconds.ToString(CultureInfo.InvariantCulture)
                : DateTimeOffset.FromUnixTimeSeconds(seconds).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            _ = response.Headers.TryAddWithoutValidation(PropertyHintHeader, text);
            var expected = withinCalendar ? TimeSpan.FromSeconds(Math.Max(0, seconds - nowSeconds)) : (TimeSpan?)null;

            var format = unix ? RetryHeaderFormat.UnixTimeSeconds : RetryHeaderFormat.Iso8601Date;
            await Assert.That(RetryDelayProviders.ReadHeader(response, PropertyHintHeader, format, now, cancellationToken)).IsEqualTo(expected);
        });
}
