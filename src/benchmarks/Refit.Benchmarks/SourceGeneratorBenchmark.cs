// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Refit.Benchmarks;

/// <summary>Benchmarks measuring the source generator throughput for cold and cached runs.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
public class SourceGeneratorBenchmark
{
    /// <summary>The compilation that the generator runs against.</summary>
    private Compilation? _compilation;

    /// <summary>The generator driver used to run the generators.</summary>
    private CSharpGeneratorDriver? _driver;

    /// <summary>Sets up the compilation and driver for the small-interface compile benchmark.</summary>
    [GlobalSetup(Target = nameof(Compile))]
    public void SetupSmall() =>
        (_compilation, _driver) = GeneratorBenchmarkHarness.Create(
            SourceGeneratorBenchmarksProjects.SmallInterface);

    /// <summary>Runs the generator against the small interface from a cold state.</summary>
    /// <returns>The resulting generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver Compile() => GlobalSetupState.Require(_driver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);

    /// <summary>Sets up the compilation and driver for the small-interface cached benchmark.</summary>
    [GlobalSetup(Target = nameof(Cached))]
    public void SetupCached() =>
        (_compilation, _driver) = GeneratorBenchmarkHarness.CreatePrimedForCachedRun(
            SourceGeneratorBenchmarksProjects.SmallInterface);

    /// <summary>Runs the generator against the small interface from a primed cached state.</summary>
    /// <returns>The resulting generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver Cached() => GlobalSetupState.Require(_driver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);

    /// <summary>Sets up the compilation and driver for the many-interfaces compile benchmark.</summary>
    [GlobalSetup(Target = nameof(CompileMany))]
    public void SetupMany() =>
        (_compilation, _driver) = GeneratorBenchmarkHarness.Create(
            SourceGeneratorBenchmarksProjects.ManyInterfaces);

    /// <summary>Runs the generator against many interfaces from a cold state.</summary>
    /// <returns>The resulting generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver CompileMany() => GlobalSetupState.Require(_driver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);

    /// <summary>Sets up the compilation and driver for the many-interfaces cached benchmark.</summary>
    [GlobalSetup(Target = nameof(CachedMany))]
    public void SetupCachedMany() =>
        (_compilation, _driver) = GeneratorBenchmarkHarness.CreatePrimedForCachedRun(
            SourceGeneratorBenchmarksProjects.ManyInterfaces);

    /// <summary>Runs the generator against many interfaces from a primed cached state.</summary>
    /// <returns>The resulting generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver CachedMany() => GlobalSetupState.Require(_driver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);

    /// <summary>Prepares the query-heavy compilation for a cold generator run.</summary>
    [GlobalSetup(Target = nameof(CompileQueryHeavy))]
    public void SetupQueryHeavy() =>
        (_compilation, _driver) = GeneratorBenchmarkHarness.Create(
            SourceGeneratorBenchmarksProjects.QueryHeavyInterface);

    /// <summary>Benchmarks a cold generator run over the query-heavy interface.</summary>
    /// <returns>The updated generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver CompileQueryHeavy() => GlobalSetupState.Require(_driver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);

    /// <summary>Prepares the query-heavy compilation for a cached generator run.</summary>
    [GlobalSetup(Target = nameof(CachedQueryHeavy))]
    public void SetupCachedQueryHeavy() =>
        (_compilation, _driver) = GeneratorBenchmarkHarness.CreatePrimedForCachedRun(
            SourceGeneratorBenchmarksProjects.QueryHeavyInterface);

    /// <summary>Benchmarks a cached generator run over the query-heavy interface.</summary>
    /// <returns>The updated generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver CachedQueryHeavy() => GlobalSetupState.Require(_driver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_compilation), out _, out _);
}
