// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks the entire numeric range of each enum backing type.</summary>
public sealed partial class EnumHelpersTests
{
    /// <summary>Verifies numeric JSON and formatting preserve values for all eight integral backing types.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task NumericHelpers_RandomBitPatterns_RoundTripAllBackingTypes() =>
        Gen.ULong.SampleAsync(static async bits =>
        {
            await AssertEnumPropertyAsync((SByteEnum)unchecked((sbyte)bits), false);
            await AssertEnumPropertyAsync((ByteEnum)unchecked((byte)bits), true);
            await AssertEnumPropertyAsync((Int16Enum)unchecked((short)bits), false);
            await AssertEnumPropertyAsync((UInt16Enum)unchecked((ushort)bits), true);
            await AssertEnumPropertyAsync((Int32Enum)unchecked((int)bits), false);
            await AssertEnumPropertyAsync((UInt32Enum)unchecked((uint)bits), true);
            await AssertEnumPropertyAsync((Int64Enum)unchecked((long)bits), false);
            await AssertEnumPropertyAsync((UInt64Enum)bits, true);
        });

    /// <summary>Verifies a JSON integer outside an enum's storage range cannot be silently truncated.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReadJsonNumericValue_OutOfRange_RejectsNarrowing() =>
        Gen.Int[byte.MaxValue + 1, int.MaxValue].SampleAsync(static async number =>
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(number);
            await Assert.That(() => ReadNumericByte(json)).Throws<OverflowException>();
        });

    /// <summary>Checks one sampled enum against the framework's invariant decimal representation.</summary>
    /// <typeparam name="TEnum">The enum type.</typeparam>
    /// <param name="value">The sample value.</param>
    /// <param name="unsigned">Whether the backing type is unsigned.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static Task AssertEnumPropertyAsync<TEnum>(TEnum value, bool unsigned)
        where TEnum : struct, Enum
    {
        var decimalText = Enum.Format(typeof(TEnum), value, "D");
        return AssertNumericEnum(value, decimalText, decimalText, unsigned);
    }

    /// <summary>Reads one JSON number using the byte-backed enum path.</summary>
    /// <param name="json">The numeric literal, encoded as UTF-8.</param>
    /// <returns>The numeric value represented as an enum.</returns>
    private static ByteEnum ReadNumericByte(byte[] json)
    {
        var reader = new Utf8JsonReader(json);
        _ = reader.Read();
        return EnumHelpers.Info<ByteEnum>.ReadJsonNumericValue(ref reader);
    }
}
