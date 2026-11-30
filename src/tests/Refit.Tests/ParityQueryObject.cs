// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>A query or form object whose members cover text, numbers, enums, dates, collections and aliases.</summary>
public sealed class ParityQueryObject
{
    /// <summary>Gets or sets a text member.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets a number member.</summary>
    public int? Count { get; set; }

    /// <summary>Gets or sets an enum member.</summary>
    public TestEnum? Kind { get; set; }

    /// <summary>Gets or sets a date member.</summary>
    public DateTime? When { get; set; }

    /// <summary>Gets or sets a collection member.</summary>
    public IEnumerable<string>? Tags { get; set; }

    /// <summary>Gets or sets a member with an alias.</summary>
    [AliasAs("renamed")]
    public string? Aliased { get; set; }
}
