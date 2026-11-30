// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks generator route, header and enum parsing against independent models.</summary>
public sealed class RequestParameterParsingHelpersTests
{
    /// <summary>The maximum parts in a header split: a name and the rest of the line.</summary>
    private const int HeaderParts = 2;

    /// <summary>Verifies brace counts must balance independently in each slash-delimited segment.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task IsPathTemplateValid_ArbitraryBraces_MatchesSegmentCounts() =>
        Gen.OneOf('{', '}', '/', '?', 'a').Array[0, 40].SampleAsync(static async chars =>
        {
            var path = new string(chars);
            var expected = path.Split('/').All(static segment => segment.Count(static c => c == '{') == segment.Count(static c => c == '}'));
            await Assert.That(RequestParameterParsingHelpers.IsPathTemplateValid(path)).IsEqualTo(expected);
        });

    /// <summary>Verifies joining keeps the route unchanged for a blank prefix and inserts a single boundary slash otherwise.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CombinePathPrefix_SlashBoundaries_MatchJoinModel() =>
        Gen.Select(Gen.OneOf(string.Empty, " ", "///", "/api", "/api///", "api/"), Gen.OneOf(string.Empty, "/", "///", "users", "//users/")).SampleAsync(static async (prefix, path) =>
        {
            var root = prefix.TrimEnd('/');
            var route = path.TrimStart('/');
            var expected = string.IsNullOrWhiteSpace(root) ? path : string.Join('/', new[] { root, route }.Where(static part => part.Length > 0));
            await Assert.That(RequestParameterParsingHelpers.CombinePathPrefix(prefix, path)).IsEqualTo(expected);
        });

    /// <summary>Verifies only query parts with a nonblank key survive and a fragment is removed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task NormalizeConstantPathForInline_QueryAndFragment_MatchFilterModel() =>
        Gen.Select(Gen.OneOf(string.Empty, "x=1", " =drop", "  ", "a", "a=1=2", "q=%20").Array[0, 12], Gen.Bool)
            .SampleAsync(static async (parts, fragment) =>
            {
                var path = $"/path?{string.Join('&', parts)}{(fragment ? "#tag?drop=1" : string.Empty)}";
                var query = string.Join('&', parts.Where(static part => !string.IsNullOrWhiteSpace(part.Split('=')[0])));
                var expected = query.Length == 0 ? "/path" : $"/path?{query}";
                var normalized = RequestParameterParsingHelpers.NormalizeConstantPathForInline(path);

                await Assert.That(normalized).IsEqualTo(expected);
                await Assert.That(RequestParameterParsingHelpers.NormalizeConstantPathForInline(normalized)).IsEqualTo(normalized);
            });

    /// <summary>Verifies static headers keep their position and take the last value for an ordinal name.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task AddStaticHeader_DuplicateNames_OverwritesInPlace() =>
        Gen.OneOf("X-A", " X-A : 1:2 ", "X-B: 2", " x-a: ", "  ", ":empty").Array[0, 16].SampleAsync(static async raw =>
        {
            var headers = new List<HeaderModel>();
            foreach (var line in raw)
            {
                RequestParameterParsingHelpers.AddStaticHeader(headers, line);
            }

            var model = raw.Where(static line => !string.IsNullOrWhiteSpace(line)).Select(static line => line.Split(':', HeaderParts))
                .GroupBy(static parts => parts[0].Trim(), StringComparer.Ordinal)
                .Select(static group => new HeaderModel(group.Key, group.Last().Skip(1).SingleOrDefault()?.Trim()));
            await Assert.That(headers.SequenceEqual(model)).IsTrue();
        });

    /// <summary>Verifies enum spellings and undefined-value fallbacks match the values used in attributes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task EnumNames_AttributeValues_MatchDefinedMembers() =>
        Gen.OneOf(Gen.Int[-2, 6], Gen.Int).SampleAsync(static async value =>
        {
            await Assert.That(RequestParameterParsingHelpers.GetBodySerializationMethodName(value))
                .IsEqualTo(Enum.GetName((BodySerializationMethod)value) ?? string.Empty);
            await Assert.That(RequestParameterParsingHelpers.GetRequestCompressionName(value))
                .IsEqualTo(Enum.GetName((RequestCompression)value) ?? nameof(RequestCompression.Default));
            await Assert.That(RequestParameterParsingHelpers.GetCompressionLevelName(value))
                .IsEqualTo(Enum.GetName((CompressionLevel)value) ?? nameof(CompressionLevel.Optimal));
        });
}
