// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks invariant form value formatting for varied numbers and strings.</summary>
public partial class DefaultFormUrlEncodedParameterFormatterTests
{
    /// <summary>Verifies numbers use the requested invariant format, while text passes through unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Format_ValuesAndFormats_MatchInvariantRendering() =>
        Gen.Select(Gen.Decimal, Gen.OneOf(null, " ", "F4", "G", "E"), Gen.Char.Array[0, 20]).SampleAsync(static async (number, format, chars) =>
        {
            var formatter = new DefaultFormUrlEncodedParameterFormatter();
            var text = new string(chars);
            var expected = number.ToString(string.IsNullOrWhiteSpace(format) ? null : format, CultureInfo.InvariantCulture);

            await Assert.That(formatter.Format(text, format)).IsSameReferenceAs(text);
            await Assert.That(formatter.Format(number, format)).IsEqualTo(expected);
            await Assert.That(formatter.Format(null, format)).IsNull();
        });
}
