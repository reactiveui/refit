// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>A nested form value that is a struct, so its property is a <c>Nullable&lt;T&gt;</c>.</summary>
/// <param name="X">The horizontal position.</param>
public readonly record struct NestedFormPoint(int X);
