// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Reflection;
using System.Runtime.CompilerServices;

namespace Refit;

/// <summary>Creates a generated client through a two-parameter constructor that was found once.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
internal sealed class GeneratedClientActivator
{
#if NET8_0_OR_GREATER
    /// <summary>The invoker bound to the constructor, which takes its arguments without an array.</summary>
    private readonly ConstructorInvoker _invoker;
#else
    /// <summary>The constructor to invoke.</summary>
    private readonly ConstructorInfo _constructor;
#endif

    /// <summary>Initializes a new instance of the <see cref="GeneratedClientActivator"/> class.</summary>
    /// <param name="constructor">The two-parameter constructor to invoke.</param>
    private GeneratedClientActivator(ConstructorInfo constructor) =>
#if NET8_0_OR_GREATER
        _invoker = ConstructorInvoker.Create(constructor);
#else
        _constructor = constructor;
#endif

    /// <summary>Wraps a constructor, when there is one.</summary>
    /// <param name="constructor">The two-parameter constructor, or <see langword="null"/> when the type has none.</param>
    /// <returns>The activator, or <see langword="null"/> when <paramref name="constructor"/> is <see langword="null"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static GeneratedClientActivator? TryCreate(ConstructorInfo? constructor) =>
        constructor is null ? null : new(constructor);

    /// <summary>Invokes the constructor.</summary>
    /// <param name="first">The first constructor argument.</param>
    /// <param name="second">The second constructor argument.</param>
    /// <returns>The created client.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal object Invoke(object? first, object? second) =>
#if NET8_0_OR_GREATER
        _invoker.Invoke(first, second);
#else
        _constructor.Invoke([first, second]);
#endif
}
