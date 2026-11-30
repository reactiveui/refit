// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Benchmarks;

/// <summary>A second-level nested value flattened into a form body by the form request-building benchmarks.</summary>
[System.Diagnostics.DebuggerDisplay("{Lat},{Lon}")]
public sealed class FormGeoBenchmarkModel
{
    /// <summary>Gets or sets the latitude.</summary>
    public double Lat { get; set; }

    /// <summary>Gets or sets the longitude.</summary>
    public double Lon { get; set; }
}
