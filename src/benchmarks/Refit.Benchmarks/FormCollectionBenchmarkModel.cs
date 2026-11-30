// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Benchmarks;

/// <summary>A form body whose fields are collections, joined and repeated.</summary>
[System.Diagnostics.DebuggerDisplay("{Ids.Count}")]
public sealed class FormCollectionBenchmarkModel
{
    /// <summary>Gets the identifiers, joined by the settings collection format.</summary>
    public List<int> Ids { get; } = [];

    /// <summary>Gets the tags, repeated once per element.</summary>
    [Query(CollectionFormat.Multi)]
    public List<string> Tags { get; } = [];

    /// <summary>Gets the sort orders, joined by commas.</summary>
    [Query(CollectionFormat.Csv)]
    public List<QuerySort> Sorts { get; } = [];
}
