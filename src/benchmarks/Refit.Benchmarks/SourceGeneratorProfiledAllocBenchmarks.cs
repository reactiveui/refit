// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnosers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Refit.Benchmarks;

/// <summary>EventPipe GC-verbose allocation profile of the Refit source generator (per-call-site allocations).</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[ShortRunJob]
[EventPipeProfiler(EventPipeProfile.GcVerbose)]
public class SourceGeneratorProfiledAllocBenchmarks
{
    /// <summary>The compilation used for the cold run.</summary>
    private Compilation? _coldCompilation;

    /// <summary>The generator driver used for the cold run.</summary>
    private CSharpGeneratorDriver? _coldDriver;

    /// <summary>The compilation used for the cached run.</summary>
    private Compilation? _cachedCompilation;

    /// <summary>The generator driver used for the cached run.</summary>
    private CSharpGeneratorDriver? _cachedDriver;

    /// <summary>Sets up the cold-run compilation and driver.</summary>
    [GlobalSetup(Target = nameof(CompileMany))]
    public void SetupCold() =>
        (_coldCompilation, _coldDriver) = GeneratorBenchmarkHarness.Create(
            SourceGeneratorBenchmarksProjects.ManyInterfaces);

    /// <summary>Runs the generator against the cold compilation.</summary>
    /// <returns>The resulting generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver CompileMany() =>
        GlobalSetupState.Require(_coldDriver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_coldCompilation), out _, out _);

    /// <summary>Sets up the cached-run compilation and driver.</summary>
    [GlobalSetup(Target = nameof(CachedMany))]
    public void SetupCached() =>
        (_cachedCompilation, _cachedDriver) = GeneratorBenchmarkHarness.CreatePrimedForCachedRun(
            SourceGeneratorBenchmarksProjects.ManyInterfaces);

    /// <summary>Runs the generator against the primed cached compilation.</summary>
    /// <returns>The resulting generator driver.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public GeneratorDriver CachedMany() =>
        GlobalSetupState.Require(_cachedDriver).RunGeneratorsAndUpdateCompilation(GlobalSetupState.Require(_cachedCompilation), out _, out _);
}
