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
/// Benchmarks a cold generator run over one file that declares many interfaces with a base list but no Refit
/// methods, the shape of a large generated client (for example a GraphQL client) compiled next to a Refit client.
/// </summary>
[System.Diagnostics.DebuggerDisplay("{InterfaceCount}")]
[ShortRunJob]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.CpuSampling)]
public class InheritedInterfaceDiscoveryBenchmarks
{
    /// <summary>The cold compilation.</summary>
    private Compilation? _compilation;

    /// <summary>The cold generator driver.</summary>
    private CSharpGeneratorDriver? _driver;

    /// <summary>Gets or sets the number of unrelated interfaces with a base list in the file.</summary>
    [Params(100, 1000)]
    public int InterfaceCount { get; set; }

    /// <summary>Builds the compilation and driver for the configured interface count.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var (compilation, driver) = GeneratorHarness.CreateColdState(BuildSource(InterfaceCount));
        _compilation = compilation;
        _driver = driver;
    }

    /// <summary>Runs the generator cold over the file.</summary>
    /// <returns>The driver after the run.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver Cold() =>
        GlobalSetupState.Require(_driver)
            .RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);

    /// <summary>Builds a file with unrelated interfaces first and one Refit client last.</summary>
    /// <param name="interfaceCount">The number of unrelated interfaces.</param>
    /// <returns>The source text.</returns>
    private static string BuildSource(int interfaceCount)
    {
        var builder = new StringBuilder(
            """
            using System.Threading.Tasks;
            using Refit;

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

        _ = builder.Append(
            """
            public interface IItemsApi
            {
                [Get("/items/{id}")]
                Task<string> Get(int id);
            }

            public interface IDerivedItemsApi : IItemsApi
            {
            }
            """);
        return builder.ToString();
    }
}
