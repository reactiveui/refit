// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of when a continuation ends the sequence.</summary>
public class PageContinuationTests
{
    /// <summary>Gets a generator of text that is sometimes empty and sometimes null.</summary>
    private static Gen<string?> TextGen { get; } =
        Gen.Select(Gen.Bool, Gen.OneOf(Gen.String, Gen.String[0, 0]), static (isNull, text) => isNull ? null : text);

    /// <summary>Verifies a string token ends the sequence exactly when it is null or empty, and otherwise carries the text.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task To_StringToken_EndsExactlyWhenNullOrEmpty() =>
        TextGen.SampleAsync(static async text =>
        {
            var continuation = PageContinuation.To(text);

            using (Assert.Multiple())
            {
                await Assert.That(continuation.HasNext).IsEqualTo(!string.IsNullOrEmpty(text));
                await Assert.That(continuation.Token).IsEqualTo(continuation.HasNext ? text : null);
            }
        });

    /// <summary>Verifies a value-type token always continues and carries its value.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task To_ValueToken_AlwaysContinuesWithTheValue() =>
        Gen.Int.SampleAsync(static async value =>
        {
            var continuation = PageContinuation.To(value);

            using (Assert.Multiple())
            {
                await Assert.That(continuation.HasNext).IsTrue();
                await Assert.That(continuation.Token).IsEqualTo(value);
            }
        });

    /// <summary>Verifies a null reference token ends the sequence and the end continuation equals the default.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task To_NullReference_EqualsTheEndContinuation()
    {
        var continuation = PageContinuation.To<object?>(null);

        using (Assert.Multiple())
        {
            await Assert.That(continuation.HasNext).IsFalse();
            await Assert.That(continuation).IsEqualTo(PageContinuation<object?>.End);
        }
    }

    /// <summary>Verifies only a continuation with a following page hands out a token.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task TryGetNext_ReturnsTheTokenOnlyWhenAPageFollows()
    {
        var hasNext = PageContinuation.To("page-2").TryGetNext(out var token);
        var endHasNext = PageContinuation<string>.End.TryGetNext(out var endToken);

        using (Assert.Multiple())
        {
            await Assert.That(hasNext).IsTrue();
            await Assert.That(token).IsEqualTo("page-2");
            await Assert.That(endHasNext).IsFalse();
            await Assert.That(endToken).IsNull();
        }
    }
}
