// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Microsoft.CodeAnalysis.CSharp;

namespace Refit.Analyzers.Tests;

/// <content>Properties for positional query arguments.</content>
public sealed partial class QueryDelimiterDiagnosticsTests
{
    /// <summary>Specifies how the generated parameter declares its query key.</summary>
    private enum QueryNaming
    {
        /// <summary>Uses only a positional delimiter.</summary>
        Positional = 0,

        /// <summary>Uses an explicit name.</summary>
        Name = 1,

        /// <summary>Uses an alias attribute.</summary>
        Alias = 2,
    }

    /// <summary>Checks the exact opt-in warnings for scalar and collection delimiters.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Analyze_PositionalDelimiters_MatchScalarAndCollectionRules(CancellationToken cancellationToken)
    {
        var delimiters = Gen.OneOf(
            Gen.OneOf('a', 'é', '中', '3', '_', '-').Array[0, 8],
            Gen.OneOf('a', 'Z', '.', '/', ' ', '\\', '"').Array[0, 8]);

        await Gen.Select(delimiters, Gen.Enum<QueryNaming>()).SampleAsync(
            async (characters, naming) =>
            {
                var delimiter = new string(characters);
                var literal = SymbolDisplay.FormatLiteral(delimiter, quote: true);
                var attribute = naming switch
                {
                    QueryNaming.Name => $"[Query({literal}, Name = \"id\")]",
                    QueryNaming.Alias => $"[AliasAs(\"id\")][Query({literal})]",
                    _ => $"[Query({literal})]"
                };
                var body = $"""
                    [Get("/items")] Task<string> Scalar({attribute} string value);
                    [Get("/items")] Task<string> Collection({attribute} string[] values);
                    """;

                // A scalar never needs a nesting delimiter. A collection only gets the warning when it resembles a name.
                var scalarWarning = naming == QueryNaming.Positional && delimiter.Length != 0;
                var collectionWarning = scalarWarning
                    && delimiter.Length > 1
                    && delimiter.Any(char.IsLetter)
                    && delimiter.All(static character => char.IsLetterOrDigit(character) || character is '_' or '-');
                var expectedCount = (scalarWarning ? 1 : 0) + (collectionWarning ? 1 : 0);
                var diagnostics = await AnalyzerFixture.RunForBodyWithDiagnostic(body, Rule, cancellationToken);
                await Assert.That(string.Join(",", diagnostics.Select(static diagnostic => diagnostic.Id)))
                    .IsEqualTo(string.Join(",", Enumerable.Repeat(Rule, expectedCount)))
                    .Because(body);

                await Assert.That(diagnostics.Count(static diagnostic => diagnostic.GetMessage().Contains("'values'", StringComparison.Ordinal)))
                    .IsEqualTo(collectionWarning ? 1 : 0)
                    .Because(body);
            },
            iter: 48,
            threads: 1);
    }
}
