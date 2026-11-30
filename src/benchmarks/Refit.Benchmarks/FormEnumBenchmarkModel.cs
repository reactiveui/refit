// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Benchmarks;

/// <summary>A form body whose fields are enums that carry <c>[EnumMember]</c> names.</summary>
[System.Diagnostics.DebuggerDisplay("{Primary}")]
public sealed class FormEnumBenchmarkModel
{
    /// <summary>Gets or sets the first sort order.</summary>
    public QuerySort Primary { get; set; }

    /// <summary>Gets or sets the second sort order.</summary>
    public QuerySort Secondary { get; set; }

    /// <summary>Gets or sets the optional third sort order.</summary>
    public QuerySort? Fallback { get; set; }
}
