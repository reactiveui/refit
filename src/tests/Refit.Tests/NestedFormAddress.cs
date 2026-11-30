// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>A nested form value with a scalar, an enum and a further nested object.</summary>
public sealed class NestedFormAddress
{
    /// <summary>Gets or sets the city.</summary>
    public string? City { get; set; }

    /// <summary>Gets or sets an enum whose member is renamed.</summary>
    public NestedFormMode Mode { get; set; }

    /// <summary>Gets or sets a nested object whose children compose their keys with an underscore.</summary>
    [Query("_")]
    public NestedFormGeo? Geo { get; set; }
}
