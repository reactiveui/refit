// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Microsoft.CodeAnalysis.CSharp;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks that consumer-defined assembly and namespace text cannot produce invalid identifiers.</summary>
public sealed class GeneratedTypeNamingTests
{
    /// <summary>Verifies names contain valid, non-keyword identifiers and assembly characters map one-for-one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task BuildRefitInternalNamespace_ArbitraryText_ProducesValidIdentifiers() =>
        Gen.OneOf(Gen.OneOf("class", "where", "9a", "a..b", "a+", string.Empty), Gen.Char.Array[0, 20].Select(static chars => new string(chars)))
            .SampleAsync(static async value =>
            {
                var segment = GeneratedTypeNaming.NormalizeNamespacePart(value);
                var names = GeneratedTypeNaming.BuildRefitInternalNamespace(value, value).Split('.');
                var scope = GeneratedTypeNaming.SanitizeAssemblyScope(value);
                var expected = new string(value.Select(static c => char.IsLetterOrDigit(c) ? c : '_').ToArray());

                await Assert.That(string.IsNullOrWhiteSpace(value) ? segment.Length == 0 : IsIdentifier(segment)).IsTrue();
                await Assert.That(names.All(IsIdentifier)).IsTrue();
                await Assert.That(scope).IsEqualTo(expected);
                await Assert.That(IsIdentifier(GeneratedTypeNaming.BuildGeneratedContainerName(value))).IsTrue();
            });

    /// <summary>Checks whether a string can appear as a bare identifier.</summary>
    /// <param name="value">The identifier text.</param>
    /// <returns>Whether the text needs no escaping in a generated name.</returns>
    private static bool IsIdentifier(string value) => SyntaxFacts.IsValidIdentifier(value)
        && SyntaxFacts.GetKeywordKind(value) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(value) == SyntaxKind.None;
}
