// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.CompilerServices;

namespace Refit;

/// <summary>Supplies null for a non-nullable parameter, so a test can check the method's runtime null guard.</summary>
internal static class NullArgument
{
    /// <summary>Gets a null reference typed as <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">The parameter type.</typeparam>
    /// <returns>A null reference.</returns>
    /// <remarks>Callers that ignore nullable warnings can still pass null, and the guard tests prove they get
    /// an argument exception rather than a later failure.</remarks>
    internal static T Of<T>()
        where T : class
    {
        object? value = null;
        return Unsafe.As<object?, T>(ref value);
    }

    /// <summary>Passes an argument list that holds null elements to an API that declares <c>object[]</c>.</summary>
    /// <param name="arguments">The arguments, some of which may be null.</param>
    /// <returns>The same array, typed as <c>object[]</c>.</returns>
    /// <remarks>The reflection request builder accepts null method arguments even though its delegates declare
    /// <c>object[]</c>; tests use this to pass optional values that are left out.</remarks>
    internal static object[] InArray(object?[] arguments) => Unsafe.As<object[]>(arguments);
}
