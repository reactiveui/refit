// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Refit;

/// <summary>Finds and creates generated implementation types by their emitted names.</summary>
internal static class GeneratedTypeResolver
{
    /// <summary>The constructor parameter types of a generated client that builds every request inline.</summary>
    private static readonly Type[] InlineConstructorParameters = [typeof(HttpClient), typeof(RefitSettings)];

    /// <summary>The constructor parameter types of a generated client that takes a request builder.</summary>
    private static readonly Type[] BuilderConstructorParameters = [typeof(HttpClient), typeof(IRequestBuilder)];

    /// <summary>Caches, per Refit interface, the inline constructor of its generated type, or <see langword="null"/> when it has none.</summary>
    private static readonly ConcurrentDictionary<Type, GeneratedClientActivator?> _inlineActivators = new();

    /// <summary>Caches, per Refit interface, its generated type and that type's request builder constructor.</summary>
    private static readonly ConcurrentDictionary<Type, (Type GeneratedType, GeneratedClientActivator? Activator)> _builderActivators = new();

    /// <summary>Resolves the generated implementation type for a Refit interface by its emitted name.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <returns>The generated implementation type.</returns>
    internal static Type Resolve(Type refitInterfaceType) =>
        TryResolve(refitInterfaceType)
        ?? throw MissingGeneratedClient.CreateException(refitInterfaceType);

    /// <summary>Resolves the generated implementation type for a Refit interface by its emitted name.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <returns>The generated implementation type, or <see langword="null"/> when none was generated.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Type? TryResolve(Type refitInterfaceType) =>
        Type.GetType(UniqueName.ForType(refitInterfaceType), false);

    /// <summary>Creates the generated client that builds every request inline, when the interface has one.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use.</param>
    /// <param name="settings">The settings the implementation will use.</param>
    /// <param name="instance">The created implementation.</param>
    /// <returns><see langword="true"/> when the generated type has a constructor taking only a client and settings.</returns>
    internal static bool TryCreateInline(Type refitInterfaceType, HttpClient client, RefitSettings settings, [NotNullWhen(true)] out object? instance)
    {
        // The name lookup and the constructor search run once per interface; every other call only invokes.
        var activator = _inlineActivators.GetOrAdd(refitInterfaceType, ResolveInline);

        instance = activator?.Invoke(client, settings);
        return instance is not null;
    }

    /// <summary>Creates the generated client that builds every request inline, when the interface has one.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use.</param>
    /// <param name="settings">The settings the implementation will use.</param>
    /// <param name="instance">The created implementation.</param>
    /// <returns><see langword="true"/> when the generated type has a constructor taking only a client and settings.</returns>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "T is bound via typeof(T); callers pass it explicitly.")]
    internal static bool TryCreateInline<T>(HttpClient client, RefitSettings settings, [MaybeNullWhen(false)] out T instance)
    {
        // The activator is held in a static of the closed generic type, so a typed call needs no dictionary lookup.
        if (InlineClient<T>.Activator is not { } activator)
        {
            instance = default;
            return false;
        }

        instance = (T)activator.Invoke(client, settings);
        return true;
    }

    /// <summary>Finds the inline constructor of the generated type of a Refit interface.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <returns>The activator, or <see langword="null"/> when no type was generated or it has no inline constructor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static GeneratedClientActivator? ResolveInline(Type refitInterfaceType) =>
        GeneratedClientActivator.TryCreate(TryResolve(refitInterfaceType)?.GetConstructor(InlineConstructorParameters));

    /// <summary>Resolves, once per interface, the generated type of a Refit interface and its request builder constructor.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <returns>The generated type, and the activator for its constructor taking a client and a request builder, or
    /// <see langword="null"/> when the type has no constructor with exactly those parameters.</returns>
    /// <exception cref="InvalidOperationException">No implementation was generated for <paramref name="refitInterfaceType"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static (Type GeneratedType, GeneratedClientActivator? Activator) ResolveBuilderClient(Type refitInterfaceType) =>
        _builderActivators.GetOrAdd(
            refitInterfaceType,
            static type =>
            {
                var generated = Resolve(type);
                return (generated, GeneratedClientActivator.TryCreate(generated.GetConstructor(BuilderConstructorParameters)));
            });

    /// <summary>Holds the inline activator of one Refit interface.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    private static class InlineClient<T>
    {
        /// <summary>The inline activator, or <see langword="null"/> when the interface has no inline generated client.</summary>
        internal static readonly GeneratedClientActivator? Activator = ResolveInline(typeof(T));
    }
}
