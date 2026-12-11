// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of how generated requests expand path templates.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>The most segments a generated template holds.</summary>
    private const int MaxSegments = 5;

    /// <summary>Gets a generator of lower-case words used as literal segments and placeholder names.</summary>
    private static Gen<string> WordGen { get; } =
        Gen.Char['a', 'z'].Array[1, 6].Select(static characters => new string(characters));

    /// <summary>Gets a generator of path values, with separators, query characters, braces, percent signs and non-ASCII text.</summary>
    private static Gen<string> PathValueGen { get; } =
        Gen.OneOf(Gen.Char[' ', '~'], Gen.OneOf('/', '?', '#', '{', '}', '%', 'é', '日'))
            .Array[0, 16].Select(static characters => new string(characters));

    /// <summary>Gets a generator of values that are already percent-encoded.</summary>
    private static Gen<string> PreEncodedValueGen { get; } =
        Gen.OneOf("a%2Fb", "x%20y", "plain", "%E2%82%AC", "a/b");

    /// <summary>Gets path templates mixing literal segments with required and optional placeholders and valid values.</summary>
    private static Gen<List<PathSegment>> SegmentsGen { get; } = Gen.Select(
        Gen.Bool,
        WordGen,
        Gen.Bool,
        Gen.Select(Gen.Bool, PathValueGen.Where(static value => value is not ("." or "..")), static (isNull, text) => isNull ? null : text),
        Gen.Bool,
        PreEncodedValueGen,
        static (isPlaceholder, word, optional, value, preEncoded, encodedValue) =>
            new PathSegment(word, isPlaceholder, optional, preEncoded && value is not null ? encodedValue : value, preEncoded && value is not null))
        .List[1, MaxSegments];

    /// <summary>Verifies expansion matches a segment-by-segment model: values are escaped, pre-encoded values are verbatim and a null optional value removes its separator.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildRequestPath_AnyTemplateAndValues_MatchesTheSegmentModel() =>
        SegmentsGen.SampleAsync(static async segments =>
        {
            var template = ToTemplate(segments, out var ranges);
            var expected = ToExpectedPath(segments);

            var path = GeneratedRequestRunner.BuildRequestPath(template, false, BindWithEncoding(segments, ranges));

            using (Assert.Multiple())
            {
                await Assert.That(path).IsEqualTo(expected);
                await Assert.That(path.AsSpan().IndexOfAny("?#{}")).IsEqualTo(-1);
            }
        });

    /// <summary>Verifies the overload without per-value encoding opt-outs escapes every value and agrees with the model.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildRequestPath_WithoutPreEncodedFlags_EscapesEveryValue() =>
        SegmentsGen.SampleAsync(static async segments =>
        {
            List<PathSegment> escaped = [.. segments.Select(static segment => segment with { PreEncoded = false })];
            var template = ToTemplate(escaped, out var ranges);

            var path = GeneratedRequestRunner.BuildRequestPath(template, false, BindEscaped(escaped, ranges));

            await Assert.That(path).IsEqualTo(ToExpectedPath(escaped));
        });

    /// <summary>Verifies a null value in a query position collapses to an empty value and removes nothing else.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildRequestPath_NullValueInQuery_LeavesAnEmptyValue() =>
        Gen.Select(WordGen, WordGen, Gen.Bool).SampleAsync(static async (path, key, optional) =>
        {
            var template = $"/{path}?{key}={(optional ? "{v?}" : "{v}")}";
            var start = template.IndexOf('{', StringComparison.Ordinal);

            var result = GeneratedRequestRunner.BuildRequestPath(template, false, BindEscaped([new(path, true, optional, null, false)], [(start, template.Length)]));

            await Assert.That(result).IsEqualTo($"/{path}?{key}=");
        });

    /// <summary>Verifies the check for unmatched parameters throws exactly when the first brace opens a placeholder that closes before the next slash.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task ThrowIfUnmatchedParameter_AnyPath_ThrowsExactlyForAnOpenPlaceholder() =>
        Gen.Char["a/{}?"].Array[0, 12].Select(static characters => new string(characters)).SampleAsync(static async path =>
        {
            var open = path.IndexOf('{', StringComparison.Ordinal);
            var close = open < 0 ? -1 : path.AsSpan(open).IndexOfAny('}', '/');
            var expected = close >= 0 && path[open + close] == '}';

            using (Assert.Multiple())
            {
                await Assert.That(GeneratedRequestRunner.ThrowIfUnmatchedParameter(path, path, true)).IsEqualTo(path);
                if (expected)
                {
                    await Assert.That(() => GeneratedRequestRunner.ThrowIfUnmatchedParameter(path, path, false)).Throws<ArgumentException>();
                }
                else
                {
                    await Assert.That(GeneratedRequestRunner.ThrowIfUnmatchedParameter(path, path, false)).IsEqualTo(path);
                }
            }
        });

    /// <summary>Verifies a template without values throws for any placeholder unless unmatched parameters are allowed.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildRequestPath_TemplateWithoutValues_ThrowsExactlyWhenAPlaceholderRemains() =>
        SegmentsGen.SampleAsync(static async segments =>
        {
            var template = ToTemplate(segments, out _);
            var hasPlaceholder = segments.Exists(static segment => segment.IsPlaceholder);

            using (Assert.Multiple())
            {
                await Assert.That(GeneratedRequestRunner.BuildRequestPath(template, true)).IsEqualTo(template);
                if (hasPlaceholder)
                {
                    await Assert.That(() => GeneratedRequestRunner.BuildRequestPath(template, false)).Throws<ArgumentException>();
                }
                else
                {
                    await Assert.That(GeneratedRequestRunner.BuildRequestPath(template, false)).IsEqualTo(template);
                }
            }
        });

    /// <summary>Verifies catch-all values reject navigation segments and otherwise preserve and escape every section.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task RoundTripEscapePath_ValidatesAndEscapesEachSection() =>
        Gen.Select(Gen.Bool, Gen.OneOf(PathValueGen, Gen.OneOf(".", ".."))).SampleAsync(static async (isNull, value) =>
        {
            string Escape() => GeneratedRequestRunner.RoundTripEscapePath(
                isNull ? null : value,
                new(),
                GeneratedParameterAttributeProvider.Empty,
                typeof(string));

            var sections = isNull ? [string.Empty] : value.Split('/');
            if (Array.Exists(sections, static section => section is "." or ".."))
            {
                await Assert.That(Escape).Throws<ArgumentException>();
                return;
            }

            var result = Escape();
            using (Assert.Multiple())
            {
                await Assert.That(result).IsEqualTo(string.Join('/', sections.Select(Uri.EscapeDataString)));
                await Assert.That(result.Split('/').Select(Uri.UnescapeDataString).SequenceEqual(sections)).IsTrue();
            }
        });

    /// <summary>Verifies the span-formatted overloads give the same path as the string overload fed the invariant text of the value.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildRequestPath_SpanFormattableValues_MatchTheStringOverload() =>
        Gen.Select(Gen.Int, Gen.Long, Gen.Guid, Gen.DateTime, Gen.OneOf("D", "N", "B"), Gen.OneOf("yyyy-MM-dd HH:mm:ss", "o", "R", "d"))
            .SampleAsync(static async (number, big, guid, date, guidFormat, dateFormat) =>
        {
            const string Template = "/items/{id}/detail";
            var start = Template.IndexOf('{', StringComparison.Ordinal);
            var range = (start, Template.IndexOf('}', StringComparison.Ordinal) + 1);
            var culture = CultureInfo.InvariantCulture;

            using (Assert.Multiple())
            {
                await Assert.That(GeneratedRequestRunner.BuildRequestPath(Template, false, range, number)).IsEqualTo(ViaString(Template, range, number.ToString(culture)));
                await Assert.That(GeneratedRequestRunner.BuildRequestPath(Template, false, range, big)).IsEqualTo(ViaString(Template, range, big.ToString(culture)));
                await Assert.That(GeneratedRequestRunner.BuildRequestPath(Template, false, range, number, "D5")).IsEqualTo(ViaString(Template, range, number.ToString("D5", culture)));
                await Assert.That(GeneratedRequestRunner.BuildRequestPath(Template, false, range, guid, guidFormat)).IsEqualTo(ViaString(Template, range, guid.ToString(guidFormat, culture)));
                await Assert.That(GeneratedRequestRunner.BuildRequestPath(Template, false, range, date, dateFormat)).IsEqualTo(ViaString(Template, range, date.ToString(dateFormat, culture)));
            }
        });

    /// <summary>Verifies legacy resolution joins the trimmed base path and the relative path, and Rfc3986 resolution returns the path unchanged.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildRelativeUri_AnyBaseAndPath_JoinsUnderLegacyAndKeepsThePathUnderRfc3986() =>
        Gen.Select(WordGen.List[0, 3], WordGen.List[0, 3], Gen.Bool).SampleAsync(static async (baseSegments, pathSegments, trailingSlash) =>
        {
            var basePath = baseSegments.Count == 0 ? "/" : $"/{string.Join('/', baseSegments)}{(trailingSlash ? "/" : string.Empty)}";
            var relative = $"/{string.Join('/', pathSegments)}";
            using var client = HttpClientTestFactory.Create(new Uri($"https://host.example{basePath}"));

            var legacy = GeneratedRequestRunner.BuildRelativeUri(client, relative, UrlResolutionMode.RefitLegacy);
            var rfc = GeneratedRequestRunner.BuildRelativeUri(client, relative, UrlResolutionMode.Rfc3986);

            using (Assert.Multiple())
            {
                await Assert.That(legacy.OriginalString).IsEqualTo((basePath == "/" ? string.Empty : basePath.TrimEnd('/')) + relative);
                await Assert.That(rfc.OriginalString).IsEqualTo(relative);
            }
        });

    /// <summary>Verifies a relative path without a leading slash is refused under legacy resolution only.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildRelativeUri_PathWithoutLeadingSlash_IsRefusedUnderLegacy() =>
        WordGen.SampleAsync(static async word =>
        {
            using var client = HttpClientTestFactory.Create(new Uri("https://host.example/api/"));

            using (Assert.Multiple())
            {
                await Assert.That(GeneratedRequestRunner.BuildRelativeUri(client, string.Empty, UrlResolutionMode.RefitLegacy).OriginalString).IsEqualTo("/api");
                await Assert.That(() => GeneratedRequestRunner.BuildRelativeUri(client, word, UrlResolutionMode.RefitLegacy)).Throws<ArgumentException>();
                await Assert.That(GeneratedRequestRunner.BuildRelativeUri(client, word, UrlResolutionMode.Rfc3986).OriginalString).IsEqualTo(word);
            }
        });

    /// <summary>Verifies the absolute and relative URL checks accept exactly the text the framework parses and return it unchanged.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task RequireUrl_AnyText_AcceptsExactlyWhatUriTryCreateAccepts() =>
        Gen.OneOf(
            PathValueGen,
            WordGen.Select(static word => $"https://{word}.example/x?y=1"),
            WordGen.Select(static word => $"{word}:{word}"),
            WordGen.Select(static word => $"/{word}/{word}"),
            WordGen.Select(static word => $"http://{word} {word}")).SampleAsync(static async text =>
        {
            var absolute = Uri.TryCreate(text, UriKind.Absolute, out _);
            var either = text.Length > 0 && Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out _);

            var parsed = Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out var uri) ? uri : null;

            using (Assert.Multiple())
            {
                await Assert.That(Accepts(() => GeneratedRequestRunner.RequireAbsoluteUrl(text), text)).IsEqualTo(absolute);
                await Assert.That(Accepts(() => GeneratedRequestRunner.RequireRelativeOrAbsoluteUrl(text), text)).IsEqualTo(either);
                await Assert.That(Accepts(() => GeneratedRequestRunner.RequireAbsoluteUrl(parsed), text)).IsEqualTo(absolute);
                await Assert.That(Accepts(() => GeneratedRequestRunner.RequireRelativeOrAbsoluteUrl(parsed), text)).IsEqualTo(either);
            }
        });

    /// <summary>Builds the template text and the placeholder ranges for generated segments.</summary>
    /// <param name="segments">The segments.</param>
    /// <param name="ranges">The start and end offset of each placeholder.</param>
    /// <returns>The template.</returns>
    private static string ToTemplate(List<PathSegment> segments, out List<(int StartIdx, int EndIdx)> ranges)
    {
        StringBuilder template = new();
        ranges = [];
        foreach (var segment in segments)
        {
            _ = template.Append('/');
            if (!segment.IsPlaceholder)
            {
                _ = template.Append(segment.Text);
                continue;
            }

            var start = template.Length;
            _ = template.Append('{').Append(segment.Text).Append(segment.IsOptional ? "?}" : "}");
            ranges.Add((start, template.Length));
        }

        return template.ToString();
    }

    /// <summary>Computes the path a template should expand to, one segment at a time.</summary>
    /// <param name="segments">The segments.</param>
    /// <returns>The expected path.</returns>
    private static string ToExpectedPath(List<PathSegment> segments)
    {
        StringBuilder path = new();
        foreach (var segment in segments)
        {
            _ = path.Append(ExpectedSegment(segment));
        }

        return path.ToString();
    }

    /// <summary>Computes the text one segment expands to, including its separator.</summary>
    /// <param name="segment">The segment.</param>
    /// <returns>The expanded text.</returns>
    private static string ExpectedSegment(PathSegment segment)
    {
        if (!segment.IsPlaceholder)
        {
            return $"/{segment.Text}";
        }

        if (segment.Value is null)
        {
            return segment.IsOptional ? string.Empty : "/";
        }

        return $"/{(segment.PreEncoded ? segment.Value : Uri.EscapeDataString(segment.Value))}";
    }

    /// <summary>Binds the placeholder values with their encoding flags.</summary>
    /// <param name="segments">The segments.</param>
    /// <param name="ranges">The placeholder ranges.</param>
    /// <returns>The replacements, ordered by template position.</returns>
    private static ((int StartIdx, int EndIdx) Range, string? Value, bool PreEncoded)[] BindWithEncoding(List<PathSegment> segments, List<(int StartIdx, int EndIdx)> ranges) =>
        [.. segments.Where(static segment => segment.IsPlaceholder).Select((segment, index) => (ranges[index], segment.Value, segment.PreEncoded))];

    /// <summary>Binds the placeholder values for the overload that always escapes.</summary>
    /// <param name="segments">The segments.</param>
    /// <param name="ranges">The placeholder ranges.</param>
    /// <returns>The replacements, ordered by template position.</returns>
    private static ((int StartIdx, int EndIdx) Range, string? Value)[] BindEscaped(List<PathSegment> segments, List<(int StartIdx, int EndIdx)> ranges) =>
        [.. segments.Where(static segment => segment.IsPlaceholder).Select((segment, index) => (ranges[index], segment.Value))];

    /// <summary>Expands a single-placeholder template through the string overload.</summary>
    /// <param name="template">The template.</param>
    /// <param name="range">The placeholder range.</param>
    /// <param name="text">The value text.</param>
    /// <returns>The expanded path.</returns>
    private static string ViaString(string template, (int StartIdx, int EndIdx) range, string text) =>
        GeneratedRequestRunner.BuildRequestPath(template, false, [(range, text)]);

    /// <summary>Runs a URL check and reports whether it accepted the text, checking an accepted result is the text itself.</summary>
    /// <param name="check">The URL check.</param>
    /// <param name="text">The text given to the check.</param>
    /// <returns><see langword="true"/> when the check accepted the text.</returns>
    private static bool Accepts(Func<string> check, string text)
    {
        try
        {
            return check() == text;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>One generated segment of a path template.</summary>
    /// <param name="Text">The literal text, or the placeholder name.</param>
    /// <param name="IsPlaceholder">Whether the segment is a placeholder.</param>
    /// <param name="IsOptional">Whether the placeholder ends with a question mark.</param>
    /// <param name="Value">The bound value, or <see langword="null"/>.</param>
    /// <param name="PreEncoded">Whether the value is inserted without escaping.</param>
    private sealed record PathSegment(string Text, bool IsPlaceholder, bool IsOptional, string? Value, bool PreEncoded);
}
