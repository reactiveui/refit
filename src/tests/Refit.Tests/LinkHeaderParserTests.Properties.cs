// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of <c>Link</c> header reading against random input.</summary>
public partial class LinkHeaderParserTests
{
    /// <summary>The characters that make a header line look like a <c>Link</c> header without ever spelling <c>rel</c>.</summary>
    private const string HeaderCharactersWithoutRel = "<>;,=\" \t\\abcxyz/:.?&%0123456789";

    /// <summary>The characters that build header lines which often reach every parser branch.</summary>
    private const string HeaderCharacters = "<>;,=\" \t\\relnxt/:.?";

    /// <summary>The relation types a generated link may carry.</summary>
    private static readonly string[] Relations = ["next", "prev", "last", "first"];

    /// <summary>Gets a generator of URI path segments that are valid in an absolute URI.</summary>
    private static Gen<string> PathGen { get; } = Gen.Char["abcdefghijklmnopqrstuvwxyz0123456789-_"].Array[1, 12].Select(static characters => new string(characters));

    /// <summary>Gets a generator of header-like text.</summary>
    private static Gen<string> HeaderTextGen { get; } = Gen.Char[HeaderCharacters].Array[0, 60].Select(static characters => new string(characters));

    /// <summary>Verifies any text, however malformed, is read without throwing.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task Find_AnyText_NeverThrows() =>
        await Assert.That(static () => Gen.Select(Gen.String, HeaderTextGen, Gen.String).Sample(static (unstructured, headerLike, relation) =>
        {
            _ = LinkHeaderParser.Find([unstructured], relation);
            _ = LinkHeaderParser.Find([headerLike, unstructured], Next);
        })).ThrowsNothing();

    /// <summary>Verifies text that never spells <c>rel</c> never yields a link.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Find_TextWithoutRelParameter_ReturnsNull() =>
        Gen.Char[HeaderCharactersWithoutRel].Array[0, 80]
            .Select(static characters => new string(characters))
            .SampleAsync(static async text => await Assert.That(LinkHeaderParser.Find([text], Next)).IsNull());

    /// <summary>Verifies a well-formed link is returned exactly as written, whichever way the relation is spelled.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Find_WellFormedLink_ReturnsTargetAsWritten() =>
        Gen.Select(PathGen, Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(static async (path, quoted, upperCase, extraParameter) =>
        {
            var target = $"https://a.example/{path}";
            var relation = upperCase ? "NEXT" : "next";
            var value = quoted ? $"\"{relation}\"" : relation;
            var parameter = extraParameter ? "; title=\"a, b\"" : string.Empty;
            var header = $"<{target}>{parameter}; rel={value}";

            var link = LinkHeaderParser.Find([header], Next);

            await Assert.That(link?.OriginalString).IsEqualTo(target);
        });

    /// <summary>Verifies a relation is matched when it is one of several in a <c>rel</c> value.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Find_RelationAmongSeveral_ReturnsTarget() =>
        Gen.Select(PathGen, Gen.Int[0, 3], Gen.Int[0, 3]).SampleAsync(static async (path, before, after) =>
        {
            var target = $"https://a.example/{path}";
            var relations = string.Join(" ", Enumerable.Repeat("prev", before).Append(Next).Concat(Enumerable.Repeat("last", after)));

            var link = LinkHeaderParser.Find([$"<{target}>; rel=\"{relations}\""], Next);

            await Assert.That(link?.OriginalString).IsEqualTo(target);
        });

    /// <summary>Verifies several links, spread over several header lines, resolve to the first one that carries the relation.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Find_ManyLinks_ReturnsFirstCarryingRelation() =>
        Gen.Select(Gen.Select(Gen.OneOf(Relations), PathGen).Array[0, 8], Gen.Int[1, 4]).SampleAsync(static async (links, chunkSize) =>
        {
            var written = links.Select(static link => (Relation: link.Item1, Target: $"https://a.example/{link.Item2}")).ToArray();
            var lines = written
                .Chunk(chunkSize)
                .Select(static chunk => string.Join(", ", chunk.Select(static link => $"<{link.Target}>; rel=\"{link.Relation}\"")))
                .ToArray();
            var expected = Array.Find(written, static link => link.Relation == Next).Target;

            var link = LinkHeaderParser.Find(lines, Next);

            await Assert.That(link?.OriginalString).IsEqualTo(expected);
        });
}
