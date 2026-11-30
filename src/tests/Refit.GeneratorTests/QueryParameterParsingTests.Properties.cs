// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Microsoft.CodeAnalysis.CSharp;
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

    /// <summary>Checks that generated query keys honor <c>Name</c> unless <c>AliasAs</c> takes precedence.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task TryBuildQueryModel_ExplicitNames_EmitsTheSelectedKey() =>
        Gen.OneOf('a', 'Z', '0', '-', ' ', 'é', '&').Array[1, 12].SampleAsync(
            static async characters =>
            {
                var suffix = new string(characters);
                var name = $"name-{suffix}";
                var alias = $"alias-{suffix}";
                var nameLiteral = SymbolDisplay.FormatLiteral(name, quote: true);
                var aliasLiteral = SymbolDisplay.FormatLiteral(alias, quote: true);
                var result = Fixture.RunGeneratorForBody(
                    $"""
                    [Get("/items")] Task<string> ByName([Query(Name = {nameLiteral})] string selection);
                    [Get("/items")] Task<string> ByAlias([Query(Name = {nameLiteral})][AliasAs({aliasLiteral})] string overrideSelection);
                    """,
                    generatedRequestBuilding: true);
                var generated = result.GeneratedSources["IGeneratedClient.g.cs"];
                await Assert.That(result.CompilationErrors).IsEmpty();
                await Assert.That(generated).Contains($".AddPreEscapedKey(\"{Uri.EscapeDataString(name)}\", refitUseDefaultFormatting ? (@selection)");
                await Assert.That(generated).Contains($".AddPreEscapedKey(\"{Uri.EscapeDataString(alias)}\", refitUseDefaultFormatting ? (@overrideSelection)");
            },
            iter: 24,
            threads: 1);
}
