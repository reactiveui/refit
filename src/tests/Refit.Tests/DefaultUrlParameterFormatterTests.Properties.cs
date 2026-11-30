// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks query and form formatting without assuming the current culture.</summary>
public sealed class DefaultUrlParameterFormatterTests
{
    /// <summary>Verifies nonblank formats take precedence in attribute, container and general order.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Format_RegisteredFormats_UsesMostSpecificNonblankFormat() =>
        Gen.Select(Gen.Int, Gen.OneOf(null, string.Empty, " ", "X"), Gen.OneOf(null, " ", "D12"), Gen.OneOf(null, "G"))
            .SampleAsync(static async (value, attribute, specific, general) =>
            {
                var formatter = new DefaultUrlParameterFormatter();
                if (specific is not null)
                {
                    formatter.AddFormat<DefaultUrlParameterFormatterTests, int>(specific);
                }

                if (general is not null)
                {
                    formatter.AddFormat<int>(general);
                }

                var provider = new GeneratedSingleTypeParameterAttributeProvider(typeof(QueryAttribute), [new QueryAttribute { Format = attribute }]);
                var format = new[] { attribute, specific, general }.FirstOrDefault(static candidate => !string.IsNullOrWhiteSpace(candidate));
                await Assert.That(formatter.Format(value, provider, typeof(DefaultUrlParameterFormatterTests))).IsEqualTo(value.ToString(format, CultureInfo.InvariantCulture));
            });
}
