// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks casing policies agree with their framework or library counterparts.</summary>
public sealed class CamelCaseUrlParameterKeyFormatterTests
{
    /// <summary>Verifies query-key camel casing agrees with System.Text.Json, and separated policies agree with each other.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Format_AnyKey_AgreesWithNamingPolicies() =>
        Gen.OneOf(Gen.Char, Gen.Char['A', 'Z'], Gen.OneOf('a', ' ', '_', '-', 'É')).Array[0, 30].SampleAsync(static async chars =>
        {
            var key = new string(chars);
            var formatter = new CamelCaseUrlParameterKeyFormatter();
            var formatted = formatter.Format(key);
            await Assert.That(formatted).IsEqualTo(JsonNamingPolicy.CamelCase.ConvertName(key));
            await Assert.That(formatter.Format($"ID {key}")).IsEqualTo($"id {key}");
            if (key.Length == 0 || !char.IsUpper(key[0]))
            {
                await Assert.That(formatted).IsSameReferenceAs(key);
            }

            await Assert.That(new SnakeCaseUrlParameterKeyFormatter().Format(key)).IsEqualTo(SeparatedCaseJsonNamingPolicy.Snake.ConvertName(key));
            await Assert.That(new KebabCaseUrlParameterKeyFormatter().Format(key)).IsEqualTo(SeparatedCaseJsonNamingPolicy.Kebab.ConvertName(key));
        });
}
