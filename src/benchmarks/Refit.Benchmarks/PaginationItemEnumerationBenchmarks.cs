// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace Refit.Benchmarks;

/// <summary>Measures enumeration through populated and empty pages without network latency.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
public class PaginationItemEnumerationBenchmarks
{
    /// <summary>The number of pages returned by the sample.</summary>
    private const int Pages = 32;

    /// <summary>One populated page, reused for the local page source.</summary>
    private static readonly int[] Items = [1];

    /// <summary>Gets or sets whether the sample alternates empty and populated pages.</summary>
    [Params(false, true)]
    public bool IncludeEmptyPages { get; set; }

    /// <summary>Enumerates all items, including runs that skip empty pages.</summary>
    /// <returns>The total of all items read.</returns>
    [Benchmark]
    public async Task<int> EnumerateItems()
    {
        var sequence = PagedEnumerable.Create(
            0,
            (index, _) => Task.FromResult(IncludeEmptyPages && int.IsOddInteger(index) ? [] : Items),
            static page => page,
            static (_, index) => index + 1 < Pages ? PageContinuation.To(index + 1) : default);
        var count = 0;
        await foreach (var item in sequence.ConfigureAwait(false))
        {
            count += item;
        }

        return count;
    }
}
