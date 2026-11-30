// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of the line-break helpers that defend against header injection.</summary>
public sealed partial class StringHelpersTests
{
    /// <summary>The longest generated text, long enough to outgrow the helper's stack buffer.</summary>
    private const int MaxTextLength = 700;

    /// <summary>Gets a generator of text that is often free of line breaks, and sometimes holds many of them.</summary>
    private static Gen<string> LineBreakTextGen { get; } =
        Gen.OneOf(Gen.Char[' ', '~'], Gen.OneOf('\r', '\n', '\0', '\ud800', '日'), Gen.Char['a', 'z'])
            .Array[0, MaxTextLength].Select(static characters => new string(characters));

    /// <summary>Verifies the helper removes exactly the carriage returns and line feeds, and returns the same instance when there are none.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task RemoveCrOrLf_AnyText_RemovesExactlyTheLineBreaks() =>
        LineBreakTextGen.SampleAsync(static async text =>
        {
            var removed = StringHelpers.RemoveCrOrLf(text);

            using (Assert.Multiple())
            {
                await Assert.That(removed).IsEqualTo(string.Concat(text.Where(static character => character is not ('\r' or '\n'))));
                await Assert.That(StringHelpers.ContainsCrOrLf(removed)).IsFalse();
                await Assert.That(ReferenceEquals(removed, text)).IsEqualTo(!StringHelpers.ContainsCrOrLf(text));
            }
        });

    /// <summary>Verifies the search helpers agree with <see cref="string.IndexOfAny(char[])"/>.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task IndexOfCrOrLf_AnyText_MatchesIndexOfAny() =>
        LineBreakTextGen.SampleAsync(static async text =>
        {
            var expected = text.AsSpan().IndexOfAny('\r', '\n');

            using (Assert.Multiple())
            {
                await Assert.That(StringHelpers.IndexOfCrOrLf(text)).IsEqualTo(expected);
                await Assert.That(StringHelpers.ContainsCrOrLf(text)).IsEqualTo(expected >= 0);
            }
        });
}
