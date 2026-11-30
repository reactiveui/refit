// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks the stable name used to resolve generated clients at runtime.</summary>
public partial class UniqueNameTests
{
    /// <summary>Verifies runtime assembly suffixes follow the same character model as the emitter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task SanitizeAssemblyName_AnyText_MapsNonAlphanumericsToUnderscores() =>
        Gen.OneOf(Gen.Char, Gen.OneOf('\uD800', '\uDC00', '.', '-', 'é', '日', ' ')).Array[0, 30].SampleAsync(static async chars =>
        {
            var input = new string(chars);
            var expected = string.Concat(chars.Select(static c => char.IsLetterOrDigit(c) ? c : '_'));
            await Assert.That(UniqueName.SanitizeAssemblyName(input)).IsEqualTo(expected);
        });

    /// <summary>Verifies a nonempty service key adds a suffix without changing the type name.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ForType_StringServiceKey_OnlyAppendsNonemptyKeys() =>
        Gen.Select(Gen.Bool, Gen.Char.Array[0, 30]).SampleAsync(static async (missing, chars) =>
        {
            var key = missing ? null : new string(chars);
            var name = UniqueName.ForType<IRfcUrlResolutionApi>();
            var expected = string.IsNullOrEmpty(key) ? name : $"{name}, ServiceKey={key}";
            await Assert.That(UniqueName.ForType<IRfcUrlResolutionApi>(key)).IsEqualTo(expected);
        });
}
