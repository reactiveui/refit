// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnosers;

namespace Refit.Benchmarks;

/// <summary>Allocation micro-benchmark for flattening per-type attribute arrays into a single array.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.GcVerbose)]
[ShortRunJob]
public class AttributeFlatteningBenchmarks
{
    /// <summary>The per-type attribute arrays supplied to the flattening call.</summary>
    private readonly Dictionary<Type, object[]> _attributes = new()
    {
        [typeof(QueryAttribute)] = [new QueryAttribute()],
        [typeof(EncodedAttribute)] = [new EncodedAttribute()],
        [typeof(AliasAsAttribute)] = [new AliasAsAttribute("field")],
    };

    /// <summary>Flattens the per-type attribute arrays into a single array.</summary>
    /// <returns>The flattened attribute count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public int FlattenAttributes() => GeneratedParameterAttributeProvider.FlattenAttributes(_attributes).Length;
}
