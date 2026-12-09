// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;

namespace Refit.Benchmarks;

/// <summary>Reads benchmark state that a <c>[GlobalSetup]</c> method assigns.</summary>
internal static class GlobalSetupState
{
    /// <summary>Returns state assigned by the benchmark's setup method.</summary>
    /// <typeparam name="T">The state type.</typeparam>
    /// <param name="value">The field the setup method assigns.</param>
    /// <returns>The assigned state.</returns>
    /// <exception cref="InvalidOperationException">The setup method has not run.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static T Require<T>(T? value)
        where T : class =>
        value ?? throw new InvalidOperationException("Run the [GlobalSetup] method before the benchmark.");
}
