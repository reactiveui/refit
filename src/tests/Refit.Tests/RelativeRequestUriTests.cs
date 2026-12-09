// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Refit.Testing;

namespace Refit.Tests;

/// <summary>Verifies a caller value can't turn a relative request into a request to another host.</summary>
public partial class RelativeRequestUriTests
{
    /// <summary>The configured client base address.</summary>
    private const string BaseAddress = "https://api.example/";

    /// <summary>The authority every request must keep.</summary>
    private const string ConfiguredAuthority = "api.example";

    /// <summary>A catch-all value that expands to the network-path reference <c>//attacker.example/collect</c>.</summary>
    private const string AttackerPath = "/attacker.example/collect";

    /// <summary>The request URI that keeps the caller's path on the configured host.</summary>
    private const string ExpectedUri = "https://api.example//attacker.example/collect";

    /// <summary>The fixture routes a caller value can be sent through.</summary>
    public enum FixtureRoute
    {
        /// <summary>Calls <see cref="IRootCatchAllApi.GetRoundTrip"/>, a root catch-all escaped per segment.</summary>
        RootRoundTrip = 0,

        /// <summary>Calls <see cref="IRootCatchAllApi.GetEncoded"/>, a root catch-all used verbatim.</summary>
        RootEncoded = 1,

        /// <summary>Calls <see cref="IRootCatchAllApi.GetUnescaped"/>, a root catch-all re-encoded as unescaped.</summary>
        RootUnescaped = 2,

        /// <summary>Calls <see cref="IRootCatchAllApi.GetEncodedUnescaped"/>, a verbatim root catch-all re-encoded as unescaped.</summary>
        RootEncodedUnescaped = 3,

        /// <summary>Calls <see cref="IRootCatchAllApi.GetEncodedSegment"/>, a verbatim root single segment.</summary>
        RootEncodedSegment = 4,

        /// <summary>Calls <see cref="ISlashlessCatchAllApi.GetRoundTrip"/>, a slash-less catch-all escaped per segment.</summary>
        SlashlessRoundTrip = 5,

        /// <summary>Calls <see cref="ISlashlessCatchAllApi.GetEncoded"/>, a slash-less catch-all used verbatim.</summary>
        SlashlessEncoded = 6,
    }

    /// <summary>Verifies each builder and resolution mode keeps a slash-leading root value on the configured host.</summary>
    /// <param name="useReflection">Whether the reflection request builder builds the request.</param>
    /// <param name="urlResolution">The URL resolution mode.</param>
    /// <param name="route">The fixture route to call.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task RootRoute_SlashLeadingValue_StaysOnConfiguredHost(
        bool useReflection,
        [Matrix(UrlResolutionMode.RefitLegacy, UrlResolutionMode.Rfc3986)] UrlResolutionMode urlResolution,
        [Matrix(FixtureRoute.RootRoundTrip, FixtureRoute.RootEncoded, FixtureRoute.RootUnescaped, FixtureRoute.RootEncodedSegment)] FixtureRoute route)
    {
        var sent = await SendAsync(useReflection, urlResolution, route, AttackerPath);

        await Assert.That(sent).IsEquivalentTo([ExpectedUri]);
    }

    /// <summary>Verifies an encoded slash that an <see cref="UriFormat.Unescaped"/> re-encode decodes can't redirect the request.</summary>
    /// <param name="useReflection">Whether the reflection request builder builds the request.</param>
    /// <param name="urlResolution">The URL resolution mode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task EncodedUnescaped_EncodedSlashValue_StaysOnConfiguredHost(
        bool useReflection,
        [Matrix(UrlResolutionMode.RefitLegacy, UrlResolutionMode.Rfc3986)] UrlResolutionMode urlResolution)
    {
        var sent = await SendAsync(useReflection, urlResolution, FixtureRoute.RootEncodedUnescaped, "%2Fattacker.example/collect");

        await Assert.That(sent).All().Satisfy(static uri => new Uri(uri).Authority, static authority => authority.IsEqualTo(ConfiguredAuthority));
    }

    /// <summary>Verifies a slash-less catch-all whose value starts with two slashes stays on the configured host.</summary>
    /// <param name="useReflection">Whether the reflection request builder builds the request.</param>
    /// <param name="route">The fixture route to call.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task SlashlessCatchAll_DoubleSlashValue_StaysOnConfiguredHost(
        bool useReflection,
        [Matrix(FixtureRoute.SlashlessRoundTrip, FixtureRoute.SlashlessEncoded)] FixtureRoute route)
    {
        var sent = await SendAsync(useReflection, UrlResolutionMode.Rfc3986, route, "//attacker.example/collect");

        await Assert.That(sent).IsEquivalentTo([ExpectedUri]);
    }

    /// <summary>Verifies the network-path values the fuzzers found never leave the configured host on any route.</summary>
    /// <param name="useReflection">Whether the reflection request builder builds the request.</param>
    /// <param name="urlResolution">The URL resolution mode.</param>
    /// <param name="route">The fixture route to call.</param>
    /// <param name="value">A value that once expanded to a network-path reference.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MatrixDataSource]
    public async Task KnownNetworkPathValue_AnyBuilderAndRoute_StaysOnConfiguredHost(
        bool useReflection,
        [Matrix(UrlResolutionMode.RefitLegacy, UrlResolutionMode.Rfc3986)] UrlResolutionMode urlResolution,
        FixtureRoute route,
        [Matrix("/attacker.example/collect", "//attacker.example/collect", "\\/attacker.example/collect", "\\attacker.example/", "%2Fattacker.example/collect")] string value)
    {
        List<string> sent;
        try
        {
            sent = await SendAsync(useReflection, urlResolution, route, value);
        }
        catch (ArgumentException) when (urlResolution == UrlResolutionMode.RefitLegacy && route is FixtureRoute.SlashlessRoundTrip or FixtureRoute.SlashlessEncoded)
        {
            // Legacy resolution rejects a route with no leading slash before anything is sent.
            return;
        }

        await Assert.That(sent).All().Satisfy(static uri => new Uri(uri).Authority, static authority => authority.IsEqualTo(ConfiguredAuthority));
    }

    /// <summary>Verifies the guard prefixes only a path whose first two characters are separators.</summary>
    /// <param name="relativePath">The expanded relative path.</param>
    /// <param name="expected">The path after the guard.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("//attacker.example/x", "/.//attacker.example/x")]
    [Arguments("///attacker.example/x", "/.///attacker.example/x")]
    [Arguments("\\/attacker.example/x", "/.\\/attacker.example/x")]
    [Arguments("/\\attacker.example/x", "/./\\attacker.example/x")]
    [Arguments("\\\\attacker.example/x", "/.\\\\attacker.example/x")]
    [Arguments("\\values", "\\values")]
    [Arguments("/values", "/values")]
    [Arguments("values", "values")]
    [Arguments("/", "/")]
    [Arguments("", "")]
    public async Task PreventNetworkPathReference_PrefixesOnlyDoubleSlashPaths(string relativePath, string expected) =>
        await Assert.That(RelativeRequestUri.PreventNetworkPathReference(relativePath)).IsEqualTo(expected);

    /// <summary>Sends one fixture call and returns every URI the handler received.</summary>
    /// <param name="useReflection">Whether the reflection request builder builds the request.</param>
    /// <param name="urlResolution">The URL resolution mode.</param>
    /// <param name="route">The fixture route to call.</param>
    /// <param name="value">The caller value passed to the route.</param>
    /// <returns>The absolute request URIs seen by the handler; empty when Refit rejected the value before sending.</returns>
    private static async Task<List<string>> SendAsync(bool useReflection, UrlResolutionMode urlResolution, FixtureRoute route, string value)
    {
        List<string> sent = [];
        var handler = new StubHttp
        {
            {
                new RouteMatcher { Template = "*", Reusable = true, },
                Reply.From(request =>
                {
                    lock (sent)
                    {
                        sent.Add(request.RequestUri?.AbsoluteUri ?? string.Empty);
                    }

                    return new(HttpStatusCode.OK) { Content = new StringContent("test"), };
                })
            },
        };

        var settings = new RefitSettings { UrlResolution = urlResolution };
        using var client = HttpClientTestFactory.Create(handler, new(BaseAddress));

        if (route is FixtureRoute.SlashlessRoundTrip or FixtureRoute.SlashlessEncoded)
        {
            var slashless = useReflection
                ? RestService.For(client, RequestBuilder.ForType<ISlashlessCatchAllApi>(settings))
                : RestService.For<ISlashlessCatchAllApi>(client, settings);
            _ = route == FixtureRoute.SlashlessEncoded ? await slashless.GetEncoded(value) : await slashless.GetRoundTrip(value);
            return sent;
        }

        var api = useReflection
            ? RestService.For(client, RequestBuilder.ForType<IRootCatchAllApi>(settings))
            : RestService.For<IRootCatchAllApi>(client, settings);

        _ = route switch
        {
            FixtureRoute.RootEncoded => await api.GetEncoded(value),
            FixtureRoute.RootUnescaped => await api.GetUnescaped(value),
            FixtureRoute.RootEncodedUnescaped => await api.GetEncodedUnescaped(value),
            FixtureRoute.RootEncodedSegment => await api.GetEncodedSegment(value),
            _ => await api.GetRoundTrip(value),
        };

        return sent;
    }
}
