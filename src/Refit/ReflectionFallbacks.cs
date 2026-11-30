// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

namespace Refit;

/// <summary>The reflection-backed fallbacks Refit.Reflection supplies for values the source generator cannot see at compile time.</summary>
/// <param name="EnumMemberValue">Reads the <c>[EnumMember]</c> value of a run-time-typed enum, or returns <see langword="null"/> when none is set.</param>
/// <param name="FlattenFormObject">Flattens a nested or run-time-typed form object into key/value entries.</param>
/// <param name="CreateDefaultJsonResolver">Creates System.Text.Json's reflection resolver for options that carry no type metadata.</param>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
internal sealed record ReflectionFallbacks(
    Func<Type, object, string?> EnumMemberValue,
    Func<object, Type, RefitSettings, string?, string?, int, IEnumerable<KeyValuePair<string?, string?>>> FlattenFormObject,
    Func<IJsonTypeInfoResolver> CreateDefaultJsonResolver) : IFormObjectFlattener
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AddObject(
        FormValueMultimap map,
        object source,
        Type sourceType,
        RefitSettings settings,
        string? keyPrefix,
        string? delimiter,
        int depth) =>
        map.AddRange(FlattenFormObject(source, sourceType, settings, keyPrefix, delimiter, depth));
}
