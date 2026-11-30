// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>A form body made of nested objects, collections and dictionaries.</summary>
public sealed class NestedFormBody
{
    /// <summary>Gets or sets a scalar.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets a nested object.</summary>
    public NestedFormAddress? Home { get; set; }

    /// <summary>Gets or sets a nested object that is serialized as an empty value when null.</summary>
    [Query(SerializeNull = true)]
    public NestedFormAddress? Work { get; set; }

    /// <summary>Gets or sets a nested object whose children compose their keys with a dash.</summary>
    [Query("-")]
    public NestedFormAddress? Billing { get; set; }

    /// <summary>Gets or sets a nested struct.</summary>
    public NestedFormPoint? Point { get; set; }

    /// <summary>Gets the enums joined with the settings' collection format.</summary>
    public List<NestedFormMode> Modes { get; } = [];

    /// <summary>Gets the enums repeated once per element.</summary>
    [Query(CollectionFormat.Multi)]
    public List<NestedFormMode> Repeated { get; } = [];

    /// <summary>Gets a dictionary of nested objects.</summary>
    public Dictionary<string, NestedFormAddress?> Offices { get; } = [];

    /// <summary>Gets a dictionary of scalars.</summary>
    public Dictionary<string, int> Counts { get; } = [];

    /// <summary>Gets a collection of booleans.</summary>
    public List<bool> Flags { get; } = [];
}
