// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using CsCheck;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks which spans of a template are reported as bound route placeholders.</summary>
public sealed partial class RequestParsingTests
{
    /// <summary>Verifies every scanner result is bounded, ordered and contained in a single segment.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task PathPlaceholderScanner_ArbitraryTemplate_ReportsValidRanges() =>
        Gen.OneOf('{', '}', '/', '?', 'a', '*', '.').Array[0, 120].Select(static chars => new string(chars))
            .SampleAsync(static async template =>
            {
                var occurrences = RequestParsing.ExtractPathParameterPlaceholderNames(template).Occurrences.ToArray();
                var previousEnd = 0;
                foreach (var (name, range) in occurrences)
                {
                    var text = template[range.Start.Value..range.End.Value];
                    await Assert.That(range.Start.Value >= previousEnd && text[0] == '{' && text[^1] == '}' && !text.Contains('/')).IsTrue();
                    var inner = text[1..^1];
                    await Assert.That(name).IsEqualTo(inner.EndsWith('?') ? inner[..^1] : inner);
                    previousEnd = range.End.Value;
                }

                var expected = ScannerPattern().Matches(template).Select(static match => match.Value);
                await Assert.That(occurrences.Select(occurrence => template[occurrence.Location.Start.Value..occurrence.Location.End.Value]).SequenceEqual(expected)).IsTrue();
            });

    /// <summary>Verifies optional markers are excluded from names but included in the matched range.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ExtractPathParameterPlaceholderNames_ValidTemplates_AgreesWithReflectionPattern() =>
        Gen.Select(Gen.OneOf("plain", "**rest", "item.name"), Gen.Bool, Gen.OneOf("/", "/literal/"))
            .Array[0, 16].SampleAsync(static async parts =>
            {
                var template = string.Concat(parts.Select(static part => $"{part.Item3}{{{part.Item1}{(part.Item2 ? "?" : string.Empty)}}}"));
                var expected = ReflectionPattern().Matches(template).Select(static match => (match.Groups[1].Value, match.Index, match.Index + match.Length));
                var locations = RequestParsing.ExtractPathParameterPlaceholderNames(template);

                var actual = locations.Occurrences.ToArray().Select(static occurrence => (occurrence.Name, occurrence.Location.Start.Value, occurrence.Location.End.Value));
                await Assert.That(actual.SequenceEqual(expected)).IsTrue();
                await Assert.That(RequestParsing.IsEmptyOrRootPath(template)).IsEqualTo(parts.Length == 0);
            });

    /// <summary>Matches what the scanner considers a candidate before binding names.</summary>
    /// <returns>The scanner reference pattern.</returns>
    [GeneratedRegex("\\{[^/}]*\\}")]
    private static partial Regex ScannerPattern();

    /// <summary>Matches the route placeholder grammar accepted by the reflection builder.</summary>
    /// <returns>The reflection reference pattern.</returns>
    [GeneratedRegex("\\{([^/?\\r\\n]*?)(\\?)?\\}")]
    private static partial Regex ReflectionPattern();
}
