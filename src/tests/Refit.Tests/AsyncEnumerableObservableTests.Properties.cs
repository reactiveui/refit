// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks observable notifications follow a finite asynchronous source.</summary>
public partial class AsyncEnumerableObservableTests
{
    /// <summary>Verifies every value precedes completion or the same exception raised by the source.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Subscribe_FiniteScript_DeliversOrderedValuesAndTerminalEvent(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int.Array[0, 15], Gen.Bool).SampleAsync(async (items, fail) =>
        {
            var error = fail ? new InvalidOperationException("scripted failure") : null;
            var observer = new RecordingObserver<int>();
            using var subscription = new AsyncEnumerableObservable<int>(RunScriptAsync(items, error, cancellationToken)).Subscribe(observer);
            await observer.Terminated.Task.WaitAsync(AwaitTimeout, cancellationToken);

            await Assert.That(observer.Snapshot().SequenceEqual(items)).IsTrue();
            await Assert.That(observer.Completed).IsEqualTo(!fail);
            await Assert.That(observer.Error).IsSameReferenceAs(error);
        });

    /// <summary>Yields the sequence in order before optionally failing.</summary>
    /// <param name="items">The values to deliver.</param>
    /// <param name="error">The failure after the values, or null to complete.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The asynchronous sequence.</returns>
    /// <exception cref="InvalidOperationException">The script ends in failure.</exception>
    private static async IAsyncEnumerable<int> RunScriptAsync(int[] items, InvalidOperationException? error, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return item;
        }

        if (error is not null)
        {
            throw error;
        }
    }
}
