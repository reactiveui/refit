// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks stub route and query matching against independent models.</summary>
public sealed partial class StubHttpTests
{
    /// <summary>The first route number in the reusable tier.</summary>
    private const int ReusableRouteOffset = 2;

    /// <summary>The authority included in a template.</summary>
    private enum TemplateOrigin
    {
        /// <summary>No authority restriction.</summary>
        Relative = 0,
        /// <summary>The request's authority.</summary>
        Matching = 1,
        /// <summary>A different authority.</summary>
        Other = 2,
    }

    /// <summary>Gets decoded query values that exercise plus and percent escaping.</summary>
    private static Gen<string> QueryValueGen { get; } = Gen.OneOf(' ', '+', '&', '%', '/', 'é', 'a').Array[0, 6].Select(static chars => new string(chars));

    /// <summary>Verifies decoded exact query matching compares multiplicities, not mere presence.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ExactQueryParams_DuplicatePairs_MatchesMultiset(CancellationToken cancellationToken) =>
        Gen.Select(QueryValueGen, Gen.Int[2, 6], Gen.Bool, Gen.Bool).SampleAsync(async (value, copies, matches, compareText) =>
        {
            var expected = Enumerable.Repeat((Key: "dup", Value: value), copies).Append((Key: "last", Value: "1")).ToArray();
            var actual = expected.ToArray();
            if (!matches)
            {
                actual[0] = ("other", value);
            }

            var encoded = EncodeQueryPairs(actual);
            var match = new RouteMatcher { Template = "/q", ExactQueryParams = compareText ? null : expected, ExactQuery = compareText ? EncodeQueryPairs(expected) : null };
            using var stub = new StubHttp { { match, Reply.Status(HttpStatusCode.OK) } };
            stub.Add(new RouteMatcher { Template = "*", Fallback = true }, Reply.Status(HttpStatusCode.NotFound));
            using var client = HttpClientTestFactory.Create(stub);
            using var response = await client.GetAsync(new Uri($"https://example.test/q?{encoded}"), cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(matches ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        });

    /// <summary>Verifies partial query matching ignores extra pairs and decodes both accepted space encodings.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Query_PartialPairs_MatchesDecodedValues(CancellationToken cancellationToken) =>
        Gen.Select(QueryValueGen, Gen.Bool, Gen.Bool).SampleAsync(async (value, plus, matches) =>
        {
            var encoded = Uri.EscapeDataString(matches ? value : $"{value}!");
            if (plus)
            {
                encoded = encoded.Replace("%20", "+", StringComparison.Ordinal);
            }

            using var stub = new StubHttp
            {
                { new RouteMatcher { Template = "/q", Query = [("v", value)] }, Reply.Status(HttpStatusCode.OK) },
                { new RouteMatcher { Template = "*", Fallback = true }, Reply.Status(HttpStatusCode.NotFound) },
            };
            using var client = HttpClientTestFactory.Create(stub);
            using var response = await client.GetAsync(new Uri($"https://example.test/q?v={encoded}&extra=1"), cancellationToken);

            await Assert.That(response.StatusCode).IsEqualTo(matches ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        });

    /// <summary>Verifies one-shot routes take priority and are consumed, while reusable routes beat fallback routes.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task SendAsync_RegisteredRouteTiers_MatchPriorityModel(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[0, 3].Array[0, 10], Gen.Int[0, 1].Array[1, 8]).SampleAsync(async (registrations, requests) =>
        {
            using var stub = new StubHttp();
            var model = registrations.Select(static (route, index) => (Route: route, Marker: $"route:{index}")).ToList();
            foreach (var (route, marker) in model)
            {
                var path = route % ReusableRouteOffset;
                var reusable = route >= ReusableRouteOffset;
                stub.Add(new RouteMatcher { Template = $"/p/{path}", Reusable = reusable }, Reply.Text(marker));
            }

            stub.Add(new RouteMatcher { Template = "*", Fallback = true }, Reply.Text("fallback"));
            using var client = HttpClientTestFactory.Create(stub);
            foreach (var request in requests)
            {
                var firstOneShot = model.FindIndex(entry => entry.Route == request);
                var firstReusable = model.FindIndex(entry => entry.Route == request + ReusableRouteOffset);
                var index = firstOneShot >= 0 ? firstOneShot : firstReusable;
                var expected = index < 0 ? "fallback" : model[index].Marker;
                await Assert.That(await client.GetStringAsync(new Uri($"https://example.test/p/{request}"), cancellationToken)).IsEqualTo(expected);
                if (firstOneShot >= 0)
                {
                    model.RemoveAt(firstOneShot);
                }
            }

            if (model.Exists(static route => route.Route < ReusableRouteOffset))
            {
                await Assert.That(stub.VerifyAllCalled).Throws<InvalidOperationException>();
            }
            else
            {
                await Assert.That(stub.VerifyAllCalled).ThrowsNothing();
            }
        });

    /// <summary>Verifies templates match placeholders only within a nonempty segment and absolute templates require the origin.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Template_RandomSegmentsAndOrigins_MatchesSegmentModel(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf("a", "b", "{id}", string.Empty).Array[1, 4], Gen.OneOf("a", "b", string.Empty).Array[1, 4], Gen.Enum<TemplateOrigin>())
            .SampleAsync(async (template, actual, origin) =>
            {
                var expected = origin != TemplateOrigin.Other && template.Length == actual.Length
                    && template.Zip(actual).All(static pair => pair.First == "{id}" ? pair.Second.Length != 0 : pair.First == pair.Second);
                var path = $"/path/{string.Join('/', template)}";
                var route = origin switch
                {
                    TemplateOrigin.Matching => $"https://example.test{path}",
                    TemplateOrigin.Other => $"http://other.test{path}",
                    _ => path,
                };
                using var stub = new StubHttp
                {
                    { new RouteMatcher { Template = route }, Reply.Status(HttpStatusCode.OK) },
                    { new RouteMatcher { Template = "*", Fallback = true }, Reply.Status(HttpStatusCode.NotFound) },
                };
                using var client = HttpClientTestFactory.Create(stub);
                using var response = await client.GetAsync(new Uri($"https://example.test/path/{string.Join('/', actual)}"), cancellationToken);

                await Assert.That(response.StatusCode).IsEqualTo(expected ? HttpStatusCode.OK : HttpStatusCode.NotFound);
            });

    /// <summary>Renders the pairs as escaped query text without changing their order or multiplicity.</summary>
    /// <param name="pairs">The decoded query pairs.</param>
    /// <returns>The query text without a leading question mark.</returns>
    private static string EncodeQueryPairs((string Key, string Value)[] pairs) =>
        string.Join('&', pairs.Select(static pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"));
}
