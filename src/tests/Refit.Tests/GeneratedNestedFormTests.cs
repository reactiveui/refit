// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace Refit.Tests;

/// <summary>Verifies generated clients flatten nested form bodies at compile time to the entries the run-time form map produces.</summary>
public sealed class GeneratedNestedFormTests
{
    /// <summary>The base address of the test client.</summary>
    private const string BaseUrl = "http://api/";

    /// <summary>A latitude with a fractional part.</summary>
    private const double Latitude = 1.5;

    /// <summary>A struct coordinate.</summary>
    private const int Coordinate = 3;

    /// <summary>The count stored under the first dictionary key.</summary>
    private const int FirstCount = 1;

    /// <summary>The count stored under the second dictionary key.</summary>
    private const int SecondCount = 2;

    /// <summary>Verifies a nested object, collections and dictionaries flatten exactly as the run-time form map flattens them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedFormBodyMatchesTheRuntimeFormMap()
    {
        var body = CreateFullBody();

        var generated = await SendAsync(body);
        var runtime = Flatten(body);

        await Assert.That(generated).IsEquivalentTo(runtime);
        await Assert.That(generated).Contains("Home.Mode=mode-one");
        await Assert.That(generated).Contains("Home.Geo_Lat=1.5");
        await Assert.That(generated).Contains("Billing-City=Rome");
        await Assert.That(generated).Contains("Work=");
        await Assert.That(generated).Contains("Point.X=3");
        await Assert.That(generated).Contains("Modes=mode-one,Two");
        await Assert.That(generated).Contains("Repeated=Two");
        await Assert.That(generated).Contains("Offices.hq.City=Paris");
        await Assert.That(generated).Contains("Counts.a=1");
        await Assert.That(generated).Contains("Flags=True,False");
    }

    /// <summary>Verifies absent nested values contribute nothing, apart from a field that opts in to an empty value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullNestedValuesAreOmittedUnlessSerializeNullIsSet()
    {
        var body = new NestedFormBody { Name = "solo" };

        var generated = await SendAsync(body);

        await Assert.That(generated).IsEquivalentTo(Flatten(body));
        await Assert.That(generated).Contains("Work=");
        await Assert.That(generated).DoesNotContain("Home.City=");
    }

    /// <summary>Verifies a custom key formatter still formats every nested key, exactly as the run-time form map does.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CustomKeyFormatterFormatsNestedKeysLikeTheRuntimeFormMap()
    {
        var body = CreateFullBody();

        var generated = await SendAsync(body, new() { UrlParameterKeyFormatter = new CamelCaseUrlParameterKeyFormatter() });

        await Assert.That(generated).IsEquivalentTo(Flatten(body, new() { UrlParameterKeyFormatter = new CamelCaseUrlParameterKeyFormatter() }));
        await Assert.That(generated).Contains("home.city=Oslo");
        await Assert.That(generated).Contains("home.geo_lat=1.5");
        await Assert.That(generated).Contains("offices.hq.city=Paris");
    }

    /// <summary>Verifies collections follow the settings' collection format, exactly as the run-time form map does.</summary>
    /// <param name="collectionFormat">The settings' collection format.</param>
    /// <param name="expected">One entry the format produces.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CollectionFormat.Multi, "Modes=Two")]
    [Arguments(CollectionFormat.Csv, "Modes=mode-one,Two")]
    [Arguments(CollectionFormat.Pipes, "Flags=True|False")]
    public async Task CollectionsFollowTheSettingsFormatLikeTheRuntimeFormMap(CollectionFormat collectionFormat, string expected)
    {
        var body = CreateFullBody();

        var generated = await SendAsync(body, new() { CollectionFormat = collectionFormat });

        await Assert.That(generated).IsEquivalentTo(Flatten(body, new() { CollectionFormat = collectionFormat }));
        await Assert.That(generated).Contains(expected);
        await Assert.That(generated).Contains("Repeated=Two");
    }

    /// <summary>Verifies an empty collection is sent as its key with an empty value when joined, and not at all when repeated.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyCollectionsMatchTheRuntimeFormMap()
    {
        var body = new NestedFormBody { Name = "solo" };

        var generated = await SendAsync(body);

        await Assert.That(generated).IsEquivalentTo(Flatten(body));
        await Assert.That(generated).Contains("Modes=");
        await Assert.That(generated).DoesNotContain("Repeated=");
    }

    /// <summary>Verifies a custom form formatter still receives every nested enum value instead of the generated map.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CustomFormFormatterReceivesNestedEnumValues()
    {
        var body = new NestedFormBody { Home = new() { Mode = NestedFormMode.One } };
        body.Modes.Add(NestedFormMode.Two);
        var settings = new RefitSettings { FormUrlEncodedParameterFormatter = new UpperCaseFormFormatter() };

        var generated = await SendAsync(body, settings);

        await Assert.That(generated).Contains("Home.Mode=ONE");
        await Assert.That(generated).Contains("Modes=TWO");
    }

    /// <summary>Verifies a dotted route placeholder reaching an enum renders that enum's member value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedRoutePropertyEnumRendersItsMemberValue()
    {
        using var handler = new CapturingHandler();
        using var client = HttpClientTestFactory.Create(handler, new(BaseUrl));
        var api = RestService.ForGenerated<IGeneratedNestedFormApi>(client, new());

        await api.Route(new() { Home = new() { Mode = NestedFormMode.One } });

        await Assert.That(handler.Path).IsEqualTo("/modes/mode-one");
    }

    /// <summary>Verifies a nested route chain with a missing link renders an empty segment.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedRoutePropertyWithMissingLinkRendersEmptySegment()
    {
        using var handler = new CapturingHandler();
        using var client = HttpClientTestFactory.Create(handler, new(BaseUrl));
        var api = RestService.ForGenerated<IGeneratedNestedFormApi>(client, new());

        await api.Route(new() { Home = null });

        await Assert.That(handler.Path).IsEqualTo("/modes/");
    }

    /// <summary>Verifies nested values of exactly their declared type take the generated path and send only the declared members.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedValueOfItsDeclaredTypeSendsOnlyTheDeclaredMembers()
    {
        var body = new PolymorphicFormBody { Person = new() { Name = "ann" }, Home = new() { City = "Oslo" } };
        body.Staff["a"] = new() { Name = "bo" };

        var generated = await SendPolymorphicAsync(body);

        await Assert.That(generated).IsEquivalentTo(Flatten(body));
        await Assert.That(generated).Contains("Person.Name=ann");
        await Assert.That(generated).Contains("Staff.a.Name=bo");
        await Assert.That(generated).Contains("Home.City=Oslo");
    }

    /// <summary>Verifies a derived instance in a nested value sends its derived members, as the run-time form map does.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DerivedNestedValueSendsItsDerivedMembers()
    {
        var body = new PolymorphicFormBody { Person = new NestedFormEmployee { Name = "ann", Badge = "b7" }, Home = new() { City = "Oslo" } };

        var generated = await SendPolymorphicAsync(body);

        await Assert.That(generated).IsEquivalentTo(Flatten(body));
        await Assert.That(generated).Contains("Person.Badge=b7");
        await Assert.That(generated).Contains("Home.City=Oslo");
    }

    /// <summary>Verifies a derived instance inside a dictionary value sends its derived members.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DerivedDictionaryValueSendsItsDerivedMembers()
    {
        var body = new PolymorphicFormBody();
        body.Staff["a"] = new NestedFormEmployee { Name = "bo", Badge = "b9" };

        var generated = await SendPolymorphicAsync(body);

        await Assert.That(generated).IsEquivalentTo(Flatten(body));
        await Assert.That(generated).Contains("Staff.a.Badge=b9");
    }

    /// <summary>Sends a polymorphic body through the generated client and returns the decoded entries.</summary>
    /// <param name="body">The form body.</param>
    /// <returns>The decoded <c>key=value</c> entries in send order.</returns>
    private static async Task<List<string>> SendPolymorphicAsync(PolymorphicFormBody body)
    {
        using var handler = new CapturingHandler();
        using var client = HttpClientTestFactory.Create(handler, new(BaseUrl));
        var api = RestService.ForGenerated<IGeneratedNestedFormApi>(client, new());

        _ = await api.PostPolymorphic(body);

        return [.. handler.Body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(Decode)];
    }

    /// <summary>Sends a body through the generated client and returns the decoded entries.</summary>
    /// <param name="body">The form body.</param>
    /// <param name="settings">The settings to use, or <see langword="null"/> for the defaults.</param>
    /// <returns>The decoded <c>key=value</c> entries in send order.</returns>
    private static async Task<List<string>> SendAsync(NestedFormBody body, RefitSettings? settings = null)
    {
        using var handler = new CapturingHandler();
        using var client = HttpClientTestFactory.Create(handler, new(BaseUrl));
        var api = RestService.ForGenerated<IGeneratedNestedFormApi>(client, settings ?? new());

        _ = await api.Post(body);

        return [.. handler.Body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(Decode)];
    }

    /// <summary>Creates a body with a value of every shape: nested objects, collections, dictionaries and a struct.</summary>
    /// <returns>The body.</returns>
    private static NestedFormBody CreateFullBody()
    {
        var body = new NestedFormBody
        {
            Name = "ann",
            Home = new() { City = "Oslo", Mode = NestedFormMode.One, Geo = new() { Lat = Latitude } },
            Work = null,
            Billing = new() { City = "Rome", Mode = NestedFormMode.Two },
            Point = new(Coordinate),
        };
        body.Modes.AddRange([NestedFormMode.One, NestedFormMode.Two]);
        body.Repeated.AddRange([NestedFormMode.Two, NestedFormMode.One]);
        body.Offices["hq"] = new() { City = "Paris" };
        body.Offices["skipped"] = null;
        body.Counts["a"] = FirstCount;
        body.Counts["b"] = SecondCount;
        body.Flags.AddRange([true, false]);
        return body;
    }

    /// <summary>Decodes one URL-encoded form pair.</summary>
    /// <param name="pair">The encoded pair.</param>
    /// <returns>The decoded pair.</returns>
    private static string Decode(string pair) => WebUtility.UrlDecode(pair);

    /// <summary>Flattens a body through the run-time form map, which the generated code must match.</summary>
    /// <typeparam name="T">The declared body type.</typeparam>
    /// <param name="body">The form body.</param>
    /// <param name="settings">The settings to use, or <see langword="null"/> for the defaults.</param>
    /// <returns>The <c>key=value</c> entries in flatten order.</returns>
    private static List<string> Flatten<T>(T body, RefitSettings? settings = null)
        where T : notnull =>
        [.. new FormValueMultimap(body, typeof(T), settings ?? new()).Select(static pair => $"{pair.Key}={pair.Value}")];

    /// <summary>Records the request a generated client sent.</summary>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        /// <summary>Gets the sent request path.</summary>
        public string Path { get; private set; } = string.Empty;

        /// <summary>Gets the sent request body.</summary>
        public string Body { get; private set; } = string.Empty;

        /// <inheritdoc/>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var requestUri = await Assert.That(request.RequestUri).IsNotNull();
            Path = requestUri.AbsolutePath;
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new(HttpStatusCode.OK) { Content = new StringContent("\"ok\"") };
        }
    }

    /// <summary>A form formatter that upper-cases every enum value, to prove customised formatting still runs.</summary>
    private sealed class UpperCaseFormFormatter : DefaultFormUrlEncodedParameterFormatter
    {
        /// <inheritdoc/>
        public override string? Format(object? value, string? formatString) =>
            value is Enum enumValue ? enumValue.ToString().ToUpperInvariant() : base.Format(value, formatString);
    }
}
