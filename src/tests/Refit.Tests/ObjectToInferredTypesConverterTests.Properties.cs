// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of the primitives the converter infers and writes.</summary>
public sealed partial class ObjectToInferredTypesConverterTests
{
    /// <summary>The largest magnitude of the whole part of a generated fractional value.</summary>
    private const int FractionRange = 100_000;

    /// <summary>The fraction added to a generated whole number.</summary>
    private const double Quarter = 0.25;

    /// <summary>The shortest run of digits that no 64-bit integer can hold.</summary>
    private const int OversizedDigits = 20;

    /// <summary>The longest run of digits generated for an oversized integer.</summary>
    private const int MaxOversizedDigits = 40;

    /// <summary>Verifies integers read back as long, and as the same value after a write.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Read_AnyInteger_IsLongAndRoundTripsThroughWrite() =>
        Gen.Long.SampleAsync(static async value =>
        {
            var written = Write(value);

            using (Assert.Multiple())
            {
                await Assert.That(Read(value.ToString(CultureInfo.InvariantCulture))).IsEqualTo(value);
                await Assert.That(Read(written)).IsEqualTo(value);
            }
        });

    /// <summary>Verifies numbers outside the long range, and fractional numbers, read back as double.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Read_FractionalOrOversizedNumber_IsDouble() =>
        Gen.Select(Gen.Int[-FractionRange, FractionRange], Gen.Int[OversizedDigits, MaxOversizedDigits]).SampleAsync(static async (whole, digits) =>
        {
            var fractional = whole + Quarter;

            using (Assert.Multiple())
            {
                await Assert.That(Read(Write(fractional))).IsEqualTo(fractional);
                await Assert.That(Read($"1{new string('0', digits)}")).IsTypeOf<double>();
            }
        });

    /// <summary>Verifies booleans and plain text round trip, and ISO dates read back as <see cref="DateTime"/>.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Read_BooleansTextAndDates_RoundTrip() =>
        Gen.Select(Gen.Bool, Gen.Char['a', 'z'].Array[0, 12], Gen.DateTime).SampleAsync(static async (flag, letters, date) =>
        {
            var text = new string(letters);
            var utc = DateTime.SpecifyKind(date, DateTimeKind.Utc);

            var read = Read($"\"{utc.ToString("O", CultureInfo.InvariantCulture)}\"");

            using (Assert.Multiple())
            {
                await Assert.That(Read(Write(flag))).IsEqualTo(flag);
                await Assert.That(Read(Write(text))).IsEqualTo(text);
                await Assert.That(read).IsTypeOf<DateTime>();
                await Assert.That((read as DateTime?)?.Ticks).IsEqualTo(utc.Ticks);
            }
        });
}
