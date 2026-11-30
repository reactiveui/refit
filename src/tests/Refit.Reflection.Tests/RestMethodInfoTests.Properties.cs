// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks reflection-based route and header metadata against string models.</summary>
public partial class RestMethodInfoTests
{
    /// <summary>The maximum parts in one header declaration: a name and the rest of the line.</summary>
    private const int HeaderParts = 2;

    /// <summary>Verifies header names and values are trimmed and the last declaration wins.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task AddHeaders_AttributeText_MatchesLastValueModel() =>
        Gen.OneOf("X-A", " X-A : 1:2 ", "X-B: 2", " x-a: ", "  ", ":empty").Array[0, 16].SampleAsync(static async lines =>
        {
            Dictionary<string, string?>? headers = null;
            RestMethodInfoInternal.AddHeaders(new(lines), ref headers);

            var expected = lines.Where(static line => !string.IsNullOrWhiteSpace(line)).Select(static line => line.Split(':', HeaderParts))
                .GroupBy(static parts => parts[0].Trim(), StringComparer.Ordinal)
                .Select(static group => KeyValuePair.Create(group.Key, group.Last().Skip(1).SingleOrDefault()?.Trim()));
            await Assert.That((headers ?? []).SequenceEqual(expected)).IsTrue();
        });

    /// <summary>Verifies prefix joining does not add a slash when the route is empty.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CombineWithPathPrefix_SlashBoundaries_MatchJoinModel() =>
        Gen.Select(Gen.OneOf(string.Empty, " ", "///", "/api", "/api///", "api/"), Gen.OneOf(string.Empty, "/", "///", "users", "//users/")).SampleAsync(static async (prefix, path) =>
        {
            var root = prefix.TrimEnd('/');
            var route = path.TrimStart('/');
            var expected = string.IsNullOrWhiteSpace(root) ? path : string.Join('/', new[] { root, route }.Where(static part => part.Length > 0));
            await Assert.That(RestMethodInfoInternal.CombineWithPathPrefix(prefix, path)).IsEqualTo(expected);
        });

    /// <summary>Verifies only line breaks and missing legacy leading slashes cause rejection.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task VerifyUrlPathIsSane_RouteText_MatchesValidationRules() =>
        Gen.Select(Gen.OneOf('a', '/', '?', '\r', '\n', ' ').Array[0, 14], Gen.Enum<UrlResolutionMode>()).SampleAsync(static async (chars, mode) =>
        {
            var path = new string(chars);
            var verify = () => RestMethodInfoInternal.VerifyUrlPathIsSane(path, mode);
            if (chars.Contains('\r') || chars.Contains('\n') || (mode == UrlResolutionMode.RefitLegacy && chars.Length != 0 && chars[0] != '/'))
            {
                await Assert.That(verify).Throws<ArgumentException>();
            }
            else
            {
                await Assert.That(verify).ThrowsNothing();
            }
        });

    /// <summary>Verifies the route pattern accepts only the placeholder spans found by a scanner and has a timeout.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ParameterRegex_BraceRuns_MatchScannerModel() =>
        Gen.OneOf('{', '}', 'a', '/', '?', '\n', '\r').Array[0, 128].SampleAsync(static async chars =>
        {
            var path = new string(chars);
            var regex = RestMethodInfoInternal.ParameterRegex();
            var matches = regex.Matches(path).Select(static match => (match.Index, match.Groups[1].Value));
            await Assert.That(matches.SequenceEqual(ScanPlaceholders(path))).IsTrue();
            await Assert.That(regex.MatchTimeout).IsEqualTo(TimeSpan.FromSeconds(1));
        });

    /// <summary>Finds the first closing brace for each legal opening brace.</summary>
    /// <param name="path">The route under test.</param>
    /// <returns>The start index and name of each non-overlapping placeholder.</returns>
    private static IEnumerable<(int Start, string Name)> ScanPlaceholders(string path)
    {
        var start = path.IndexOf('{');
        while (start >= 0)
        {
            var end = path.IndexOfAny(['}', '/', '?', '\n', '\r'], start + 1);
            if (end < 0)
            {
                yield break;
            }

            if (path[end] != '}' && (path[end] != '?' || end + 1 >= path.Length || path[end + 1] != '}'))
            {
                start = path.IndexOf('{', start + 1);
                continue;
            }

            yield return (start, path[(start + 1)..end]);
            start = path.IndexOf('{', end + 1);
        }
    }
}
