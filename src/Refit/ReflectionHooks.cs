// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

namespace Refit;

/// <summary>
/// The points where core Refit would need reflection. Core Refit never uses reflection, so each one reads the
/// fallbacks the Refit.Reflection package registered through <c>RestService.RegisterReflectionFallbacks</c>, or
/// explains how to avoid needing them.
/// </summary>
/// <remarks>
/// Refit.Reflection compiles its own <c>ReflectionHooks</c> with the same members, backed by reflection, into the
/// shared code it builds from source, so its request builder keeps the reflection behaviour.
/// </remarks>
internal static class ReflectionHooks
{
    /// <summary>The registered fallbacks, or <see langword="null"/> when none are registered.</summary>
    private static ReflectionFallbacks? _current;

    /// <summary>Gets the registered fallbacks, or <see langword="null"/> when none are registered.</summary>
    internal static ReflectionFallbacks? Current => Volatile.Read(ref _current);

    /// <summary>Registers the fallbacks. The first registration wins and later calls leave it unchanged.</summary>
    /// <param name="fallbacks">The fallbacks to register.</param>
    /// <returns>The registered fallbacks, which are <paramref name="fallbacks"/> only for the first call.</returns>
    internal static ReflectionFallbacks Register(ReflectionFallbacks fallbacks) =>
        Interlocked.CompareExchange(ref _current, fallbacks, null) ?? fallbacks;

    /// <summary>Reads the <c>[EnumMember]</c> value of a run-time-typed enum through the registered fallbacks.</summary>
    /// <param name="enumType">The enum type.</param>
    /// <param name="value">The boxed enum value.</param>
    /// <returns>The configured value, or <see langword="null"/> when none is set or no fallbacks are registered.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string? GetEnumMemberValue(Type enumType, object value) =>
        GetEnumMemberValue(Current, enumType, value);

    /// <summary>Reads the <c>[EnumMember]</c> value of a run-time-typed enum through the given fallbacks.</summary>
    /// <param name="fallbacks">The fallbacks, or <see langword="null"/> when none are registered.</param>
    /// <param name="enumType">The enum type.</param>
    /// <param name="value">The boxed enum value.</param>
    /// <returns>The configured value, or <see langword="null"/> when none is set or there are no fallbacks.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string? GetEnumMemberValue(ReflectionFallbacks? fallbacks, Type enumType, object value) =>
        fallbacks?.EnumMemberValue(enumType, value);

    /// <summary>Determines whether a resolver is the reflection-based <see cref="DefaultJsonTypeInfoResolver"/>.</summary>
    /// <param name="resolver">The resolver to test.</param>
    /// <returns><see langword="true"/> when fallbacks are registered and the resolver is reflection based.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsReflectionResolver(IJsonTypeInfoResolver resolver) =>
        IsReflectionResolver(Current, resolver);

    /// <summary>Determines whether a resolver is the reflection-based resolver when the given fallbacks are registered.</summary>
    /// <param name="fallbacks">The fallbacks, or <see langword="null"/> when none are registered.</param>
    /// <param name="resolver">The resolver to test.</param>
    /// <returns><see langword="true"/> when fallbacks exist and the resolver is reflection based.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsReflectionResolver(ReflectionFallbacks? fallbacks, IJsonTypeInfoResolver resolver) =>
        fallbacks is not null && resolver is DefaultJsonTypeInfoResolver;

    /// <summary>Copies the modifiers of reflection resolvers onto another resolver.</summary>
    /// <param name="resolver">The resolver that receives the modifiers.</param>
    /// <param name="reflective">The reflection resolvers whose modifiers are kept.</param>
    /// <returns>The resolver with every modifier added, or the same resolver when no fallbacks are registered.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IJsonTypeInfoResolver CarryModifiers(IJsonTypeInfoResolver resolver, List<IJsonTypeInfoResolver> reflective) =>
        CarryModifiers(Current, resolver, reflective);

    /// <summary>Copies the modifiers of reflection resolvers onto another resolver when the given fallbacks are registered.</summary>
    /// <param name="fallbacks">The fallbacks, or <see langword="null"/> when none are registered.</param>
    /// <param name="resolver">The resolver that receives the modifiers.</param>
    /// <param name="reflective">The reflection resolvers whose modifiers are kept.</param>
    /// <returns>The resolver with every modifier added, or the same resolver when there are no fallbacks.</returns>
    internal static IJsonTypeInfoResolver CarryModifiers(
        ReflectionFallbacks? fallbacks,
        IJsonTypeInfoResolver resolver,
        List<IJsonTypeInfoResolver> reflective)
    {
        if (fallbacks is null)
        {
            return resolver;
        }

        foreach (var reflectionResolver in reflective)
        {
            foreach (var modifier in ((DefaultJsonTypeInfoResolver)reflectionResolver).Modifiers)
            {
                resolver = resolver.WithAddedModifier(modifier);
            }
        }

        return resolver;
    }

    /// <summary>Creates System.Text.Json's reflection resolver or explains how to avoid needing one.</summary>
    /// <returns>A new reflection resolver.</returns>
    /// <exception cref="NotSupportedException">No reflection fallbacks are registered.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IJsonTypeInfoResolver CreateDefaultJsonResolver() =>
        CreateDefaultJsonResolver(Current);

    /// <summary>Creates System.Text.Json's reflection resolver from the given fallbacks or explains how to avoid needing one.</summary>
    /// <param name="fallbacks">The fallbacks, or <see langword="null"/> when none are registered.</param>
    /// <returns>A new reflection resolver.</returns>
    /// <exception cref="NotSupportedException"><paramref name="fallbacks"/> is <see langword="null"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IJsonTypeInfoResolver CreateDefaultJsonResolver(ReflectionFallbacks? fallbacks) =>
        (fallbacks
        ?? throw new NotSupportedException(
            "These JSON serializer options have no type metadata, and core Refit never builds it by reflection. Do one of "
            + "these: (1) add [JsonSerializable(typeof(YourType))] for every request body and response type to a "
            + "JsonSerializerContext, then pass it with RefitSettings.ForJsonContext(YourContext.Default) or "
            + "RestService.ForGenerated<T>(client, YourContext.Default); (2) set JsonSerializerOptions.TypeInfoResolver on "
            + "the options you give SystemTextJsonContentSerializer; (3) reference the Refit.Reflection package and call "
            + "ReflectionSupport.EnsureRegistered() to use reflection-based JSON, which is not trim or Native AOT safe."))
        .CreateDefaultJsonResolver();

    /// <summary>Gets the flattener for nested or run-time-typed form values or explains how to avoid needing one.</summary>
    /// <returns>A flattener backed by the registered fallbacks.</returns>
    /// <exception cref="NotSupportedException">No reflection fallbacks are registered.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IFormObjectFlattener RequireFormObjectFlattener() =>
        RequireFormObjectFlattener(Current);

    /// <summary>Gets the flattener backed by the given fallbacks or explains how to avoid needing one.</summary>
    /// <param name="fallbacks">The fallbacks, or <see langword="null"/> when none are registered.</param>
    /// <returns>A flattener backed by <paramref name="fallbacks"/>.</returns>
    /// <exception cref="NotSupportedException"><paramref name="fallbacks"/> is <see langword="null"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IFormObjectFlattener RequireFormObjectFlattener(ReflectionFallbacks? fallbacks) =>
        fallbacks
        ?? throw new NotSupportedException(
            "Flattening a nested or run-time-typed form value needs reflection. Use a form body the source generator "
            + "can see at compile time, or reference the Refit.Reflection package and call "
            + "ReflectionSupport.EnsureRegistered().");
}
