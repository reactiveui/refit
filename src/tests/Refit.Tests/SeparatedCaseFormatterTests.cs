// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of how <see cref="SeparatedCaseFormatter"/> splits identifiers into words.</summary>
public class SeparatedCaseFormatterTests
{
    /// <summary>The separator used by the checks.</summary>
    private const char Separator = '-';

    /// <summary>Gets a generator of identifiers made of letters, digits and underscores.</summary>
    private static Gen<string> IdentifierGen { get; } = Gen.Char["abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_"].Array[0, 30].Select(static characters => new string(characters));

    /// <summary>Verifies any text, including lone surrogates, is formatted without throwing.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task Format_AnyText_NeverThrows() =>
        await Assert.That(static () => Gen.Select(Gen.String, Gen.Char).Sample(static (key, separator) => _ = SeparatedCaseFormatter.Format(key, separator))).ThrowsNothing();

    /// <summary>Verifies removing the separators leaves the identifier in lower case, so no character is lost or changed.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Format_Identifier_OnlyInsertsSeparatorsAndLowersCase() =>
        IdentifierGen.SampleAsync(static async key =>
        {
            var formatted = SeparatedCaseFormatter.Format(key, Separator);

            await Assert.That(formatted.Replace(Separator.ToString(), string.Empty, StringComparison.Ordinal)).IsEqualTo(key.ToLowerInvariant());
        });

    /// <summary>Verifies formatting twice gives the same result as formatting once.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Format_Twice_IsSameAsOnce() =>
        IdentifierGen.SampleAsync(static async key =>
        {
            var once = SeparatedCaseFormatter.Format(key, Separator);

            await Assert.That(SeparatedCaseFormatter.Format(once, Separator)).IsEqualTo(once);
        });

    /// <summary>Verifies the output never starts with a separator, never holds two in a row, and never contains an upper-case letter.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Format_Identifier_HasNoLeadingOrDoubledSeparatorAndNoUpperCase() =>
        IdentifierGen.SampleAsync(static async key =>
        {
            var formatted = SeparatedCaseFormatter.Format(key, Separator);

            using var scope = Assert.Multiple();
            await Assert.That(formatted.StartsWith(Separator)).IsFalse();
            await Assert.That(formatted.Contains($"{Separator}{Separator}", StringComparison.Ordinal)).IsFalse();
            await Assert.That(formatted.Any(char.IsUpper)).IsFalse();
        });

    /// <summary>Verifies an identifier with no upper-case letters comes back unchanged.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Format_LowerCaseIdentifier_IsUnchanged() =>
        Gen.Char["abcdefghijklmnopqrstuvwxyz0123456789_"].Array[0, 30]
            .Select(static characters => new string(characters))
            .SampleAsync(static async key => await Assert.That(SeparatedCaseFormatter.Format(key, Separator)).IsEqualTo(key));

    /// <summary>Verifies a boundary is placed between each lower-case or digit character and a following upper-case letter.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Format_LowerThenUpper_SplitsWords() =>
        Gen.Select(Gen.Char["abcdefghijklmnopqrstuvwxyz"], Gen.Char["abcdefghijklmnopqrstuvwxyz0123456789"].Array[1, 5])
            .Select(static (first, rest) => first + new string(rest))
            .Array[1, 5]
            .SampleAsync(static async words =>
            {
                var key = string.Concat(words.Select(static word => char.ToUpperInvariant(word[0]) + word[1..]));
                var expected = string.Join(Separator, words.Select(static word => word.ToLowerInvariant()));

                await Assert.That(SeparatedCaseFormatter.Format(key, Separator)).IsEqualTo(expected);
            });
}
