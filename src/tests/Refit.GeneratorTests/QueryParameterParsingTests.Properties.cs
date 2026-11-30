// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks how query attribute format strings are classified.</summary>
public sealed class QueryParameterParsingTests
{
    /// <summary>Verifies a blank format is absent while a nonblank format is kept verbatim.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task NormalizeFormat_AnyText_PreservesNonblankFormat() =>
        Gen.Select(Gen.Bool, Gen.OneOf('a', ' ', '\t', '\u0085', '\u2000').Array[0, 12]).SampleAsync(static async (missing, chars) =>
        {
            var format = missing ? null : new string(chars);
            await Assert.That(QueryParameterParsing.NormalizeFormat(format)).IsEqualTo(missing || chars.All(char.IsWhiteSpace) ? null : format);
        });
}
