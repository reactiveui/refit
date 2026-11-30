// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Benchmarks;

/// <summary>A form body whose fields are dictionaries of scalars and of nested objects.</summary>
[System.Diagnostics.DebuggerDisplay("{Counts.Count}")]
public sealed class FormDictionaryBenchmarkModel
{
    /// <summary>Gets the counts by name.</summary>
    public Dictionary<string, int> Counts { get; } = [];

    /// <summary>Gets the offices by name.</summary>
    public Dictionary<string, FormAddressBenchmarkModel> Offices { get; } = [];
}
