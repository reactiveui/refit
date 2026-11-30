// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>A derived form value whose extra member is only known from its run-time type.</summary>
public sealed class NestedFormEmployee : NestedFormPerson
{
    /// <summary>Gets or sets the badge number text, which the declared type does not have.</summary>
    public string? Badge { get; set; }
}
