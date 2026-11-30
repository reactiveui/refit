// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Serialization;

namespace Refit.Tests;

/// <summary>An enum with one member that renames itself through <c>[EnumMember]</c>.</summary>
public enum NestedFormMode
{
    /// <summary>The renamed member.</summary>
    [EnumMember(Value = "mode-one")]
    One = 0,

    /// <summary>The member that keeps its name.</summary>
    Two = 1,
}
