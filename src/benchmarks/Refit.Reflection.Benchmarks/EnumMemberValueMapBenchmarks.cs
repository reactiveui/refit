// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnosers;
using Refit.Benchmarks;

namespace Refit.Reflection.Benchmarks;

/// <summary>Allocation micro-benchmark for building the uncached <c>[EnumMember]</c> value map of an enum type.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.GcVerbose)]
[ShortRunJob]
public class EnumMemberValueMapBenchmarks
{
    /// <summary>The runtime enum type inspected by the map build.</summary>
    private readonly Type _enumType = typeof(QuerySort);

    /// <summary>Builds the uncached <c>[EnumMember]</c> value map for the enum type.</summary>
    /// <returns>The map entry count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    public int CreateEnumMemberValueMap() => EnumMemberValues.CreateEnumMemberValueMap(_enumType).Count;
}
