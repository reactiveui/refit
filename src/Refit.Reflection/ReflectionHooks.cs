// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace Refit;

/// <summary>Supplies the reflection form flattener to this assembly's copy of the shared form map.</summary>
internal static class ReflectionHooks
{
    /// <summary>The flattener used by this assembly's form maps.</summary>
    private static readonly FormObjectFlattener Flattener = new();

    /// <summary>Gets the reflection form flattener.</summary>
    /// <returns>The flattener.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IFormObjectFlattener RequireFormObjectFlattener() => Flattener;

    /// <summary>Flattens a source object into form entries for core Refit's form map.</summary>
    /// <param name="source">The object source.</param>
    /// <param name="sourceType">The type whose readable public properties are flattened.</param>
    /// <param name="settings">The Refit settings controlling formatting.</param>
    /// <param name="keyPrefix">The parent key prefix, or <see langword="null"/> for a top-level object.</param>
    /// <param name="delimiter">The delimiter composing each property key under the prefix.</param>
    /// <param name="depth">The current nesting depth.</param>
    /// <returns>The flattened entries.</returns>
    internal static IEnumerable<KeyValuePair<string?, string?>> Flatten(
        object source,
        Type sourceType,
        RefitSettings settings,
        string? keyPrefix,
        string? delimiter,
        int depth)
    {
        var map = new FormValueMultimap(null, settings);
        Flattener.AddObject(map, source, sourceType, settings, keyPrefix, delimiter, depth);

        // Core Refit copies a collection into its own form map in one block, so the entries are handed over as one.
        return map.AsCollection();
    }
}
