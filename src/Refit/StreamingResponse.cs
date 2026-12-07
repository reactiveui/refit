// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace Refit;

/// <summary>Adapts item streams from Refit endpoints.</summary>
public static class StreamingResponse
{
    /// <summary>Creates a cold observable that starts a new response stream for each subscription.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="startStream">Starts a fresh stream, typically a Refit method returning an asynchronous sequence.</param>
    /// <returns>An observable that cancels its stream when the subscription is disposed.</returns>
    public static IObservable<T> ToObservable<T>(Func<IAsyncEnumerable<T>> startStream)
    {
        ArgumentExceptionHelper.ThrowIfNull(startStream);
        return new AsyncEnumerableObservable<T>(ReadAsync(startStream, CancellationToken.None));
    }

    /// <summary>Starts and reads a fresh sequence when enumerated.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="startStream">Starts a fresh stream.</param>
    /// <param name="cancellationToken">A token to cancel enumeration.</param>
    /// <returns>The fresh sequence.</returns>
    private static async IAsyncEnumerable<T> ReadAsync<T>(
        Func<IAsyncEnumerable<T>> startStream,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var item in startStream().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return item;
        }
    }
}
