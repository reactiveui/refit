// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Benchmarks;

/// <summary>A form body with nested objects two levels deep.</summary>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed class FormNestedBenchmarkModel
{
    /// <summary>Gets or sets the name.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the home address.</summary>
    public FormAddressBenchmarkModel? Home { get; set; }

    /// <summary>Gets or sets the work address.</summary>
    public FormAddressBenchmarkModel? Work { get; set; }
}
