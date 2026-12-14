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

namespace Refit.Generator.Benchmarks;

/// <summary>
/// Benchmarks the generator over one file that declares many interfaces with a base list but no Refit methods,
/// the shape of a large generated client (for example a GraphQL client), next to a Refit client in another file.
/// </summary>
[System.Diagnostics.DebuggerDisplay("{InterfaceCount}")]
[ShortRunJob]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.CpuSampling)]
public class InheritedInterfaceDiscoveryBenchmarks
{
    /// <summary>The Refit client, kept in its own file.</summary>
    private const string ClientSource =
        """
        using System.Threading.Tasks;
        using Refit;

        namespace RefitGeneratorBench;

        public interface IItemsApi
        {
            [Get("/items/{id}")]
            Task<string> Get(int id);
        }

        public interface IDerivedItemsApi : IItemsApi
        {
        }
        """;

    /// <summary>The cold compilation.</summary>
    private Compilation? _coldCompilation;

    /// <summary>The cold generator driver.</summary>
    private CSharpGeneratorDriver? _coldDriver;

    /// <summary>The compilation after an unrelated edit.</summary>
    private Compilation? _incrementalCompilation;

    /// <summary>The generator driver primed on the compilation before the edit.</summary>
    private GeneratorDriver? _incrementalDriver;

    /// <summary>Gets or sets the number of unrelated interfaces with a base list in the file.</summary>
    [Params(100, 1000)]
    public int InterfaceCount { get; set; }

    /// <summary>Builds the cold and primed states for the configured interface count.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var (compilation, driver) = GeneratorHarness.CreateColdState(BuildUnrelatedSource(InterfaceCount));
        compilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(ClientSource));
        _coldCompilation = compilation;
        _coldDriver = driver;

        // An unrelated type mirrors a keystroke edit, as in GeneratorHarness.CreatePrimedState.
        _incrementalDriver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out _);
        _incrementalCompilation = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("struct BenchUnrelated { }"));
    }

    /// <summary>Runs the generator cold.</summary>
    /// <returns>The driver after the run.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver Cold() =>
        GlobalSetupState.Require(_coldDriver)
            .RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_coldCompilation), out _, out _);

    /// <summary>Re-runs the primed generator after an unrelated edit.</summary>
    /// <returns>The driver after the run.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver Incremental() =>
        GlobalSetupState.Require(_incrementalDriver)
            .RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_incrementalCompilation), out _, out _);

    /// <summary>Builds a file of unrelated interfaces that all derive from one base interface.</summary>
    /// <param name="interfaceCount">The number of unrelated interfaces.</param>
    /// <returns>The source text.</returns>
    private static string BuildUnrelatedSource(int interfaceCount)
    {
        var builder = new StringBuilder(
            """
            namespace RefitGeneratorBench;

            public interface IEntity
            {
                string Id { get; }
            }

            """);
        for (var i = 0; i < interfaceCount; i++)
        {
            _ = builder
                .Append("public interface IModel").Append(i).Append(" : IEntity\n{\n")
                .Append("    string Name").Append(i).Append(" { get; }\n")
                .Append("    int Count").Append(i).Append(" { get; }\n")
                .Append("}\n\n");
        }

        return builder.ToString();
    }
}
