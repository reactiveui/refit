// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit;

/// <summary>Reads the value returned by a member that a test invoked through reflection or an untyped delegate.</summary>
internal static class ReflectionResult
{
    /// <summary>Gets the returned value as the type the test expects.</summary>
    /// <typeparam name="T">The expected type, such as a <see cref="System.Threading.Tasks.Task{TResult}"/>.</typeparam>
    /// <param name="result">The value the member returned.</param>
    /// <returns>The value as <typeparamref name="T"/>.</returns>
    /// <exception cref="InvalidOperationException">The member returned null or a value of another type.</exception>
    internal static T As<T>(object? result) =>
        result is T value
            ? value
            : throw new InvalidOperationException($"Expected a {typeof(T)} but the member returned {result?.GetType().ToString() ?? "null"}.");
}
