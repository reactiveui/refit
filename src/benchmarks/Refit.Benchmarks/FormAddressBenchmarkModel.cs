// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Benchmarks;

/// <summary>A nested address flattened into a form body by the form request-building benchmarks.</summary>
[System.Diagnostics.DebuggerDisplay("{City}")]
public sealed class FormAddressBenchmarkModel
{
    /// <summary>Gets or sets the city.</summary>
    public string? City { get; set; }

    /// <summary>Gets or sets the postal code.</summary>
    public string? Zip { get; set; }

    /// <summary>Gets or sets how results for this address are sorted.</summary>
    public QuerySort Sort { get; set; }

    /// <summary>Gets or sets the position of the address.</summary>
    public FormGeoBenchmarkModel? Geo { get; set; }
}
