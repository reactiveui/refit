// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnosers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Refit.Benchmarks;
using Refit.Generator;

namespace Refit.Generator.Benchmarks;

/// <summary>Measures a small query model and a wide query model that uses reflection fallback.</summary>
[System.Diagnostics.DebuggerDisplay("{PropertyCount}")]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.CpuSampling)]
public class QueryObjectExpansionBenchmarks
{
    /// <summary>A query object small enough to generate inline.</summary>
    private const int InlineProperties = 32;

    /// <summary>A query object just outside the inline budget.</summary>
    private const int FallbackProperties = QueryObjectPropertyParsing.MaxInlineProperties + 1;

    /// <summary>The compilation that contains the query object.</summary>
    private Compilation? _compilation;

    /// <summary>The fresh generator driver.</summary>
    private CSharpGeneratorDriver? _driver;

    /// <summary>The method whose query parameter is classified.</summary>
    private IMethodSymbol? _method;

    /// <summary>The HTTP method attribute used by the inline classifier.</summary>
    private INamedTypeSymbol? _httpMethodAttribute;

    /// <summary>The formattable type used by the inline classifier.</summary>
    private INamedTypeSymbol? _formattable;

    /// <summary>Gets or sets the number of declared properties.</summary>
    [Params(InlineProperties, FallbackProperties)]
    public int PropertyCount { get; set; }

    /// <summary>Builds the source against the same references used by the other generator benchmarks.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var source = new StringBuilder();
        _ = source.AppendLine(
            """
            using System.Threading.Tasks;
            using Refit;
            public interface IQueryApi
            {
                [Get("/items")] Task<string> Search([Query] Filters filter);
            }
            public sealed class Filters
            {
            """);
        for (var index = 0; index < PropertyCount; index++)
        {
            _ = source.Append("public int Value").Append(index).AppendLine(" { get; set; }");
        }

        _ = source.Append('}');
        var compilation = GeneratorHarness.BuildCompilation(source.ToString());
        _compilation = compilation;
        _driver = CSharpGeneratorDriver.Create(new InterfaceStubGeneratorV2().AsSourceGenerator());
        _method = GeneratorHarness.GetRefitMethodSymbols(compilation)[0];
        _httpMethodAttribute = GeneratorHarness.GetHttpMethodBaseAttributeSymbol(compilation);
        _formattable = GeneratorHarness.GetFormattableSymbol(compilation);
    }

    /// <summary>Measures the shared request classification without the generator driver or emitted source.</summary>
    /// <returns>Whether the query fits the inline budget.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool ClassifyQueryRequest() =>
        InlineRequestClassification.CanBuildRequestInline(
            GlobalSetupState.Require(_method),
            GlobalSetupState.Require(_httpMethodAttribute),
            _formattable);

    /// <summary>Runs the generator for the query object and consumes the result.</summary>
    /// <returns>The driver holding the generated implementation.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GeneratorDriver GenerateQueryRequest() =>
        GlobalSetupState.Require(_driver)
            .RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);
}
