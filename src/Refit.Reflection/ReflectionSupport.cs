// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

namespace Refit;

/// <summary>Registers the reflection support that core Refit calls when a generated client meets a value only reflection can handle.</summary>
public static class ReflectionSupport
{
    /// <summary>
    /// Registers the reflection fallbacks with core Refit through <c>RestService.RegisterReflectionFallbacks</c>: run-time
    /// <c>[EnumMember]</c> values, nested or run-time-typed form values, and reflection JSON for options without
    /// metadata. The source generator already covers every value whose type it can see at compile time, so these
    /// only serve values typed <c>object</c> or otherwise unknown until run time. It is safe to call more than once,
    /// and every reflection entry point in the Refit.Reflection packages calls it. Call it yourself when a
    /// generated client needs those fallbacks and nothing else loads this package.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EnsureRegistered() =>
        RestService.RegisterReflectionFallbacks(
            EnumMemberValues.GetEnumMemberValue,
            ReflectionHooks.Flatten,
            static () => new DefaultJsonTypeInfoResolver());

    /// <summary>Creates a form map for a source object, registering the reflection support first.</summary>
    /// <param name="source">The source object or dictionary to convert into form entries.</param>
    /// <param name="settings">The Refit settings controlling formatting.</param>
    /// <returns>The created form map.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FormValueMultimap CreateFormMap(object source, RefitSettings settings)
    {
        EnsureRegistered();
        return new(source, settings);
    }
}
