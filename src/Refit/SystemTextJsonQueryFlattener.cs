// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Refit;

/// <summary>
/// The type-parameter-independent flattening engine behind <see cref="SystemTextJsonQueryConverter{T}"/>. Kept
/// non-generic so a single copy of the walk is shared across every closed converter instantiation.
/// </summary>
internal static class SystemTextJsonQueryFlattener
{
    /// <summary>The recursion cap that bounds a cyclic runtime object graph.</summary>
    private const int MaxDepth = 32;

    /// <summary>Determines whether a value renders as a single query value rather than a nested object.</summary>
    /// <param name="value">The value to inspect.</param>
    /// <returns><see langword="true"/> for strings and formattable scalars.</returns>
    internal static bool IsSimpleQueryValue(object value) =>
        value is string or bool or char or IFormattable or Uri or System.Globalization.CultureInfo;

    /// <summary>Walks a value's JSON properties and appends each non-null one.</summary>
    /// <param name="value">The object to flatten.</param>
    /// <param name="keyPrefix">The key prefix for this object's properties.</param>
    /// <param name="builder">The query-string builder to append to.</param>
    /// <param name="settings">The active Refit settings.</param>
    /// <param name="options">The serializer options supplying the type metadata.</param>
    /// <param name="depth">The current recursion depth.</param>
    /// <param name="ancestors">The objects on the current traversal path, allocated only for nested objects.</param>
    internal static void FlattenObject(
        object value,
        string keyPrefix,
        ref GeneratedQueryStringBuilder builder,
        RefitSettings settings,
        JsonSerializerOptions options,
        int depth,
        List<object>? ancestors = null)
    {
        var properties = options.GetTypeInfo(value.GetType()).Properties;
        for (var i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            if (property.Get is not { } getter)
            {
                continue;
            }

            var propertyValue = getter(value);
            if (propertyValue is null)
            {
                continue;
            }

            var key = keyPrefix + property.Name;
            if (TryAppendValue(key, propertyValue, ref builder, settings) || depth >= MaxDepth)
            {
                continue;
            }

            // Only track the current path, so a shared child can still appear under two different keys.
            ancestors ??= [value];
            if (ContainsAncestor(ancestors, propertyValue))
            {
                continue;
            }

            ancestors.Add(propertyValue);
            try
            {
                FlattenObject(propertyValue, $"{key}.", ref builder, settings, options, depth + 1, ancestors);
            }
            finally
            {
                ancestors.RemoveAt(ancestors.Count - 1);
            }
        }
    }

    /// <summary>Appends scalar and collection values without descending into their properties.</summary>
    /// <param name="key">The fully qualified query key.</param>
    /// <param name="propertyValue">The non-null property value.</param>
    /// <param name="builder">The query-string builder to append to.</param>
    /// <param name="settings">The active Refit settings.</param>
    /// <returns>Whether the value was appended without descending.</returns>
    private static bool TryAppendValue(
        string key,
        object propertyValue,
        ref GeneratedQueryStringBuilder builder,
        RefitSettings settings)
    {
        if (IsSimpleQueryValue(propertyValue))
        {
            builder.Add(key, Format(propertyValue, settings), false);
            return true;
        }

        if (propertyValue is not IEnumerable enumerable)
        {
            return false;
        }

        builder.BeginCollection(key, settings.CollectionFormat, false);
        foreach (var element in enumerable)
        {
            builder.AddCollectionValue(element is null ? null : Format(element, settings));
        }

        builder.EndCollection();
        return true;
    }

    /// <summary>Checks for an ancestor by reference, without invoking user-defined equality.</summary>
    /// <param name="ancestors">The current traversal path.</param>
    /// <param name="value">The next object to visit.</param>
    /// <returns>Whether the object is on the current path.</returns>
    private static bool ContainsAncestor(List<object> ancestors, object value)
    {
        foreach (var ancestor in ancestors)
        {
            if (ReferenceEquals(ancestor, value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Formats one value through the configured URL parameter formatter.</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="settings">The active Refit settings.</param>
    /// <returns>The formatted value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string? Format(object value, RefitSettings settings) =>
        settings.UrlParameterFormatter.Format(value, GeneratedParameterAttributeProvider.Empty, value.GetType());
}
