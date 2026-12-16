// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Tests for classifying a request with the analyzer's reporting options.</summary>
public sealed class InlineRequestClassificationAnalysisTests
{
    /// <summary>The diagnostic reported for a metadata parameter the generator cannot pass on.</summary>
    private const string InvalidJsonTypeInfoId = "RF014";

    /// <summary>The diagnostic reported for a source-generation-only attribute without an inline request.</summary>
    private const string SourceGenOnlyAttributeId = "RF007";

    /// <summary>The declarations the sample interfaces use.</summary>
    private const string Prelude =
        """
        using System.Collections.Generic;
        using System.Text.Json.Serialization.Metadata;
        using System.Threading.Tasks;
        using Refit;

        namespace AnalysisTest;

        public sealed class Order { public string? Id { get; set; } }

        public sealed class Other { public string? Id { get; set; } }

        public sealed class OrderPage
        {
            public List<Order>? Items { get; set; }

            public string? Next { get; set; }
        }

        public interface IApi
        {
        """;

    /// <summary>Verifies diagnostics found while classifying are passed to the analyzer's callback.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InvalidMetadataParameterIsReported(CancellationToken cancellationToken)
    {
        List<Diagnostic> reported = [];

        var request = Classify(
            """[Get("/a")] Task<Order> A(JsonTypeInfo<Other> info);""",
            new(true, reported.Add, cancellationToken));

        var diagnostic = await Assert.That(reported).HasSingleItem();
        await Assert.That(diagnostic.Id).IsEqualTo(InvalidJsonTypeInfoId);
        await Assert.That(request.Generation.Fallback.IsNone).IsFalse();
    }

    /// <summary>Verifies a clean method reports nothing to the analyzer's callback.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValidMethodReportsNothing(CancellationToken cancellationToken)
    {
        List<Diagnostic> reported = [];

        var request = Classify("""[Get("/a")] Task<Order> A(JsonTypeInfo<Order> info);""", new(true, reported.Add, cancellationToken));

        await Assert.That(reported).IsEmpty();
        await Assert.That(request.Generation.CanGenerateInline).IsTrue();
    }

    /// <summary>Verifies the classifier stops when the analysis is cancelled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CancelledAnalysisThrows()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var options = new RequestAnalysisOptions(true, static _ => { }, cancelled.Token);

        await Assert.That(() => Classify("""[Get("/a")] Task<Order> A();""", options))
            .Throws<OperationCanceledException>();
    }

    /// <summary>Verifies a cancellation raised while reporting stops the classifier after the first diagnostic.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CancelWhileReportingStopsEarly()
    {
        using var source = new CancellationTokenSource();
        List<Diagnostic> reported = [];
        var options = new RequestAnalysisOptions(
            true,
            diagnostic =>
            {
                reported.Add(diagnostic);
                source.Cancel();
            },
            source.Token);

        await Assert.That(() => Classify(
                """[Get("/a")] Task<Order> A(JsonTypeInfo<Other> first, JsonTypeInfo<Other> second);""",
                options))
            .Throws<OperationCanceledException>();
        await Assert.That(reported.Count).IsEqualTo(1);
    }

    /// <summary>Verifies a metadata parameter is reported, and nothing else is parsed, when generated requests are off.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequestsOffReportsMetadataParameter(CancellationToken cancellationToken)
    {
        List<Diagnostic> reported = [];

        var request = Classify(
            """[Get("/a")] Task<Order> A(JsonTypeInfo<Order> info);""",
            new(false, reported.Add, cancellationToken));

        var diagnostic = await Assert.That(reported).HasSingleItem();
        await Assert.That(diagnostic.Id).IsEqualTo(InvalidJsonTypeInfoId);
        await Assert.That(diagnostic.GetMessage()).Contains("generated request building is switched off");
        await Assert.That(request).IsEqualTo(RequestModel.Empty);
    }

    /// <summary>Verifies only the first metadata parameter is reported when generated requests are off.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequestsOffReportsOnlyFirstMetadataParameter(CancellationToken cancellationToken)
    {
        List<Diagnostic> reported = [];

        _ = Classify(
            """[Get("/a")] Task<Order> A(JsonTypeInfo<Order> first, JsonTypeInfo<Other> second);""",
            new(false, reported.Add, cancellationToken));

        await Assert.That(reported.Count).IsEqualTo(1);
    }

    /// <summary>Verifies a method with ordinary parameters reports nothing about metadata when generated requests are off.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequestsOffIgnoresOrdinaryParameters(CancellationToken cancellationToken)
    {
        List<Diagnostic> reported = [];

        var request = Classify("""[Get("/a")] Task<Order> A(int id, string name);""", new(false, reported.Add, cancellationToken));

        await Assert.That(reported).IsEmpty();
        await Assert.That(request).IsEqualTo(RequestModel.Empty);
    }

    /// <summary>Verifies a paged method is reported when generated requests are off.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequestsOffReportsPagedAttribute(CancellationToken cancellationToken)
    {
        List<Diagnostic> reported = [];

        _ = Classify(
            """[Get("/a")] [Paged(Next = "Next")] PagedEnumerable<OrderPage, Order> A([PageToken] string? token);""",
            new(false, reported.Add, cancellationToken));

        var diagnostic = await Assert.That(reported).HasSingleItem();
        await Assert.That(diagnostic.Id).IsEqualTo(SourceGenOnlyAttributeId);
    }

    /// <summary>Verifies a query-only attribute is reported when generated requests are off.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RequestsOffReportsQueryNameAttribute(CancellationToken cancellationToken)
    {
        List<Diagnostic> reported = [];

        _ = Classify(
            """[Get("/a")] Task<Order> A([QueryName("q")] string value);""",
            new(false, reported.Add, cancellationToken));

        var diagnostic = await Assert.That(reported).HasSingleItem();
        await Assert.That(diagnostic.Id).IsEqualTo(SourceGenOnlyAttributeId);
    }

    /// <summary>Classifies the single method of a sample interface with the generator's own classifier.</summary>
    /// <param name="member">The interface member source.</param>
    /// <param name="options">The analysis options.</param>
    /// <returns>The parsed request.</returns>
    private static RequestModel Classify(string member, in RequestAnalysisOptions options)
    {
        var tree = CSharpSyntaxTree.ParseText($"{Prelude}\n{member}\n}}");
        var compilation = Fixture.CreateLibrary(tree);
        var method = compilation.RequireType("AnalysisTest.IApi")
            .GetMembers()
            .OfType<IMethodSymbol>()
            .Single();
        var adapterInterface = ReturnTypeAdapterParsing.ResolveReturnTypeAdapterInterface(compilation);
        return InlineRequestClassification.ClassifyRequest(
            method,
            compilation.RequireType("Refit.HttpMethodAttribute"),
            compilation.GetTypeByMetadataName("System.IFormattable"),
            adapterInterface,
            ReturnTypeAdapterParsing.DiscoverReturnTypeAdapters(compilation, adapterInterface, CancellationToken.None),
            QueryParameterParsing.ResolveIndexedCollectionFormatValue(compilation),
            options);
    }
}
