// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>A form body whose nested values are declared as a class that can be derived from.</summary>
public sealed class PolymorphicFormBody
{
    /// <summary>Gets or sets a nested person, which may hold a derived instance.</summary>
    public NestedFormPerson? Person { get; set; }

    /// <summary>Gets or sets a nested sealed address, whose run-time type is always the declared one.</summary>
    public NestedFormAddress? Home { get; set; }

    /// <summary>Gets the staff by name, whose values may hold derived instances.</summary>
    public Dictionary<string, NestedFormPerson?> Staff { get; } = [];
}
