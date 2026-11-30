// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>A route object whose dotted placeholder reaches an enum two levels down.</summary>
public sealed class NestedFormRoute
{
    /// <summary>Gets or sets the nested address the route reads.</summary>
    public NestedFormAddress? Home { get; set; }
}
