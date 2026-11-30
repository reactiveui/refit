// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Microsoft.CodeAnalysis.CSharp;

namespace Refit.Analyzers.Tests;

/// <content>Properties for the analyzer's request contracts.</content>
public sealed partial class RefitInterfaceAnalyzerTests
{
    /// <summary>Special parameter kinds that can repeat in generated method declarations.</summary>
    private enum ParameterKind
    {
        /// <summary>A cancellation token.</summary>
        Token = 0,

        /// <summary>A nullable cancellation token.</summary>
        NullableToken = 1,

        /// <summary>A supported header dictionary.</summary>
        Headers = 2,

        /// <summary>An unsupported header collection type.</summary>
        InvalidHeaders = 3,

        /// <summary>An authorization value.</summary>
        Authorization = 4,

        /// <summary>A request body.</summary>
        Body = 5,
    }

    /// <summary>Checks all diagnostics for mixed valid and invalid routes and parameter lists.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task Analyze_MixedRequestShapes_ReportsExactlyTheExpectedDiagnostics(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Bool, Gen.Enum<ParameterKind>().Array[0, 9], Gen.Int[1, 9999])
            .SampleAsync(
                (multipart, backslash, unbound, missingVerb, parameters, suffix) =>
                {
                    var route = $"/items{suffix}" + (backslash ? "\\details" : "/details");
                    var routeLiteral = SymbolDisplay.FormatLiteral(route, quote: true);
                    var declarations = parameters.Select(static (kind, index) => $"{ParameterType(kind)} argument{index}");
                    var body = $$"""
                        [Post({{routeLiteral}})] Task<string> Route();
                        [Get("/items/{id}")] Task<string> Placeholder(string {{(unbound ? "wrongId" : "id")}});
                        {{(multipart ? "[Multipart]" : string.Empty)}}
                        [Post("/items")] Task<string> Parameters({{string.Join(", ", declarations)}});
                        {{(missingVerb ? string.Empty : "[Get(\"/ready\")]")}} Task<string> Ready();
                        """;
                    var expected = ExpectedParameterDiagnostics(parameters, multipart);
                    if (backslash)
                    {
                        expected.AddRange([InvalidRouteBackslashDiagnosticId, GeneratedRequestBuildingFallbackDiagnosticId]);
                    }

                    if (unbound)
                    {
                        expected.Add("RF015");
                    }

                    if (missingVerb)
                    {
                        expected.Add("RF001");
                    }

                    return AssertDiagnostics(body, expected, cancellationToken);
                },
                iter: 48,
                threads: 1);

    /// <summary>Checks generation constraints for multipart parts, paging and JSON metadata.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task Analyze_GenerationConstraints_MatchReturnAndParameterContracts(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Bool, Gen.Int[1, 9999]).SampleAsync(
            (untypedPart, invalidPaging, wrongMetadata, suffix) =>
            {
                var expected = new List<string> { InvalidRouteBackslashDiagnosticId, GeneratedRequestBuildingFallbackDiagnosticId, "RF007" };
                if (untypedPart)
                {
                    expected.Add(GeneratedRequestBuildingFallbackDiagnosticId);
                }

                if (invalidPaging)
                {
                    expected.AddRange([GeneratedRequestBuildingFallbackDiagnosticId, "RF013"]);
                }

                if (wrongMetadata)
                {
                    expected.AddRange([GeneratedRequestBuildingFallbackDiagnosticId, "RF014"]);
                }

                var body = $$"""
                    public record Page(string[] Items, string Next);
                    [Multipart, Post("/upload/{{suffix}}")]
                    Task<string> Upload({{(untypedPart ? "object" : "string")}} part);
                    [Get(@"/bad\pages"), Paged(Next = "Next")]
                    PagedEnumerable<Page, string> Fallback([PageToken] string token);
                    [Get("/pages/{{suffix}}")] {{(invalidPaging ? string.Empty : "[Paged(Next = \"Next\")]")}}
                    PagedEnumerable<Page, string> Pages([PageToken] string token);
                    [Get("/metadata/{{suffix}}")]
                    Task<string> Metadata(System.Text.Json.Serialization.Metadata.JsonTypeInfo<{{(wrongMetadata ? "int" : "string")}}> metadata);
                    """;
                return AssertDiagnostics(body, expected, cancellationToken);
            },
            iter: 24,
            threads: 1);

    /// <summary>Compares all diagnostic IDs, including repeats and unexpected analyzer failures.</summary>
    /// <param name="body">The generated interface body.</param>
    /// <param name="expected">The expected diagnostic IDs.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the assertion.</returns>
    private static async Task AssertDiagnostics(string body, List<string> expected, CancellationToken cancellationToken)
    {
        var diagnostics = await AnalyzerFixture.RunForBodyWithDiagnostic(body, "RF016", cancellationToken);
        await Assert.That(string.Join(",", diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal)))
            .IsEqualTo(string.Join(",", expected.Order(StringComparer.Ordinal)))
            .Because(body);
    }

    /// <summary>Models the limits on how many special parameters can appear in a request.</summary>
    /// <param name="parameters">The generated parameter kinds.</param>
    /// <param name="multipart">Whether the method is multipart.</param>
    /// <returns>The diagnostic IDs, including one per excess parameter.</returns>
    private static List<string> ExpectedParameterDiagnostics(ParameterKind[] parameters, bool multipart)
    {
        var tokens = parameters.Count(static kind => kind is ParameterKind.Token or ParameterKind.NullableToken);
        var headers = parameters.Count(static kind => kind is ParameterKind.Headers or ParameterKind.InvalidHeaders);
        var invalidHeaders = parameters.Count(static kind => kind == ParameterKind.InvalidHeaders);
        var bodies = parameters.Count(static kind => kind == ParameterKind.Body);
        var authorizations = parameters.Count(static kind => kind == ParameterKind.Authorization);
        var invalidMultipartBody = multipart && bodies != 0;
        var fallsBack = tokens > 1
            || parameters.Count(static kind => kind == ParameterKind.Headers) > 1
            || bodies > 1
            || authorizations > 1
            || invalidMultipartBody;
        return
        [
            .. Enumerable.Repeat("RF004", Math.Max(0, tokens - 1)),
            .. Enumerable.Repeat("RF005", invalidHeaders),
            .. Enumerable.Repeat("RF008", Math.Max(0, headers - 1)),
            .. Enumerable.Repeat("RF009", Math.Max(0, authorizations - 1)),
            .. Enumerable.Repeat("RF011", Math.Max(0, bodies - 1)),
            .. Enumerable.Repeat("RF012", invalidMultipartBody ? 1 : 0),
            .. Enumerable.Repeat(GeneratedRequestBuildingFallbackDiagnosticId, fallsBack ? 1 : 0)
        ];
    }

    /// <summary>Renders a parameter's attributes and declared type.</summary>
    /// <param name="kind">The parameter kind.</param>
    /// <returns>The parameter declaration without its name.</returns>
    private static string ParameterType(ParameterKind kind) =>
        kind switch
        {
            ParameterKind.Token => "CancellationToken",
            ParameterKind.NullableToken => "CancellationToken?",
            ParameterKind.Headers => "[HeaderCollection] IDictionary<string, string>",
            ParameterKind.InvalidHeaders => "[HeaderCollection] string",
            ParameterKind.Authorization => "[Authorize] string",
            _ => "[Body] string"
        };
}
