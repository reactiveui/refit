// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Compares requests from the generated and reflection builders.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>The base address of the test client.</summary>
    private const string BaseUrl = "http://api/v1/";

    /// <summary>The most elements a generated collection holds.</summary>
    private const int MaxElements = 4;

    /// <summary>The message used when a call finished without the server seeing a request.</summary>
    private const string NoObservationMessage = "The server observed no request.";

    /// <summary>Gets a generator of text with reserved characters, spaces, slashes and non-ASCII characters.</summary>
    private static Gen<string> TextGen { get; } =
        Gen.OneOf(Gen.Char[' ', '~'], Gen.OneOf('/', '?', '#', '&', '=', '%', '+', 'é', '日'))
            .Array[0, 12].Select(static characters => new string(characters));

    /// <summary>Gets short lowercase names for headers and form fields.</summary>
    private static Gen<string> ParityWordGen { get; } = Gen.Char['a', 'z'].Array[1, 6].Select(static letters => new string(letters));

    /// <summary>Gets a generator of custom header names.</summary>
    private static Gen<string> HeaderNameGen { get; } = ParityWordGen.Select(static word => $"X-{word}");

    /// <summary>Gets a generator of text that is sometimes null.</summary>
    private static Gen<string?> OptionalTextGen { get; } =
        Gen.Select(Gen.Bool, TextGen, static (isNull, text) => isNull ? null : text);

    /// <summary>Gets nullable path values whose escaped URI text is not rewritten by dot-segment normalization.</summary>
    private static Gen<string?> ParityPathGen { get; } = OptionalTextGen.Select(static text =>
        text?.Split('/').Any(static segment => segment is "." or "..") == true ? $"id{text.Replace('.', '_')}" : text);

    /// <summary>Gets a generator of settings, covering both URL resolution modes, every key formatter and every collection format.</summary>
    private static Gen<Func<RefitSettings>> SettingsGen { get; } = Gen.Select(
        Gen.OneOf(UrlResolutionMode.RefitLegacy, UrlResolutionMode.Rfc3986),
        Gen.OneOf<Func<IUrlParameterKeyFormatter>>(
            static () => new DefaultUrlParameterKeyFormatter(),
            static () => new CamelCaseUrlParameterKeyFormatter(),
            static () => new SnakeCaseUrlParameterKeyFormatter(),
            static () => new KebabCaseUrlParameterKeyFormatter()),
        Gen.OneOf(CollectionFormat.Multi, CollectionFormat.Csv, CollectionFormat.Ssv, CollectionFormat.Tsv, CollectionFormat.Pipes),
        static (resolution, formatter, collectionFormat) =>
            (Func<RefitSettings>)(() => new() { UrlResolution = resolution, UrlParameterKeyFormatter = formatter(), CollectionFormat = collectionFormat }));

    /// <summary>Gets a generator of enum values that are sometimes null.</summary>
    private static Gen<TestEnum?> OptionalEnumGen { get; } =
        Gen.Select(Gen.Bool, Gen.OneOf(TestEnum.A, TestEnum.B, TestEnum.C), static (isNull, value) => isNull ? null : (TestEnum?)value);

    /// <summary>Gets a generator of numbers that are sometimes null.</summary>
    private static Gen<int?> OptionalNumberGen { get; } =
        Gen.Select(Gen.Bool, Gen.Int, static (isNull, value) => isNull ? null : (int?)value);

    /// <summary>Gets a generator of dates that are sometimes null.</summary>
    private static Gen<DateTime?> OptionalDateGen { get; } =
        Gen.Select(Gen.Bool, Gen.DateTime, static (isNull, value) => isNull ? null : (DateTime?)value);

    /// <summary>Gets a generator of query objects.</summary>
    private static Gen<ParityQueryObject> QueryObjectGen { get; } = Gen.Select(
        OptionalTextGen,
        OptionalNumberGen,
        OptionalEnumGen,
        OptionalDateGen,
        Gen.Select(Gen.Bool, TextGen.List[0, MaxElements], static (isNull, tags) => isNull ? null : tags),
        OptionalTextGen,
        static (name, count, kind, when, tags, aliased) =>
            new ParityQueryObject { Name = name, Count = count, Kind = kind, When = when, Tags = tags, Aliased = aliased });

    /// <summary>Gets a generator of calls to the path methods.</summary>
    private static Gen<ParityCall> PathCallGen { get; } = Gen.OneOf(
        ParityPathGen.Select(static id => new ParityCall(nameof(IGeneratedParityApi.ById), [id], api => api.ById(id))),
        Gen.Select(ParityPathGen, Gen.Int, static (id, count) => new ParityCall(nameof(IGeneratedParityApi.ByIdAndCount), [id, count], api => api.ByIdAndCount(id, count))),
        ParityPathGen.Select(static id => new ParityCall(nameof(IGeneratedParityApi.Optional), [id], api => api.Optional(id))),
        ParityPathGen.Select(static path => new ParityCall(nameof(IGeneratedParityApi.CatchAll), [path], api => api.CatchAll(path))),
        ParityPathGen.Select(static name =>
        {
            var path = new ParityQueryObject { Name = name ?? string.Empty };
            return new ParityCall(nameof(IGeneratedParityApi.ByObjectProperty), [path], api => api.ByObjectProperty(path));
        }));

    /// <summary>Gets a generator of calls to the query methods.</summary>
    private static Gen<ParityCall> QueryCallGen { get; } = Gen.OneOf(
        Gen.Select(OptionalTextGen, OptionalNumberGen, OptionalEnumGen, OptionalDateGen, static (q, page, kind, when) =>
            new ParityCall(nameof(IGeneratedParityApi.Scalars), [q, page, kind, when], api => api.Scalars(q, page, kind, when))),
        QueryObjectGen.Select(static query => new ParityCall(nameof(IGeneratedParityApi.QueryObject), [query], api => api.QueryObject(query))),
        CollectionCallGen(nameof(IGeneratedParityApi.Multi), static (api, values) => api.Multi(values)),
        CollectionCallGen(nameof(IGeneratedParityApi.Csv), static (api, values) => api.Csv(values)),
        CollectionCallGen(nameof(IGeneratedParityApi.Ssv), static (api, values) => api.Ssv(values)),
        CollectionCallGen(nameof(IGeneratedParityApi.Tsv), static (api, values) => api.Tsv(values)),
        CollectionCallGen(nameof(IGeneratedParityApi.Pipes), static (api, values) => api.Pipes(values)));

    /// <summary>Gets a generator of calls to the header and body methods.</summary>
    private static Gen<ParityCall> HeaderAndBodyCallGen { get; } = Gen.OneOf(
        Gen.Select(OptionalTextGen, Gen.Dictionary(HeaderNameGen, ParityWordGen)[0, MaxElements], static (value, extra) =>
            new ParityCall(nameof(IGeneratedParityApi.Headers), [value, extra], api => api.Headers(value, extra))),
        Gen.Dictionary(ParityWordGen, OptionalTextGen)[0, MaxElements].Select(static form =>
            new ParityCall(nameof(IGeneratedParityApi.UrlEncoded), [form], api => api.UrlEncoded(form))),
        QueryObjectGen.Select(static form => new ParityCall(nameof(IGeneratedParityApi.UrlEncodedObject), [form], api => api.UrlEncodedObject(form))));

    /// <summary>Verifies path placeholders expand identically in both builders.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task PathCalls_AnyValuesAndSettings_SendIdenticalRequests() => AssertParityAsync(PathCallGen);

    /// <summary>Verifies scalar, object and collection queries are written identically in both builders.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task QueryCalls_AnyValuesAndSettings_SendIdenticalRequests() => AssertParityAsync(QueryCallGen);

    /// <summary>Verifies headers and URL-encoded bodies are written identically in both builders.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task HeaderAndBodyCalls_AnyValuesAndSettings_SendIdenticalRequests() => AssertParityAsync(HeaderAndBodyCallGen);

    /// <summary>Verifies the comparison observes real requests, so equal results are not two empty observations.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task Observation_SimpleCall_RecordsTheRequest()
    {
        var ok = new ParityCall(nameof(IGeneratedParityApi.ById), ["a b"], static api => api.ById("a b"));

        var generated = await SendGeneratedAsync(ok, new());
        var reflected = await SendReflectedAsync(ok, new());

        using (Assert.Multiple())
        {
            await Assert.That(generated.Uri).IsEqualTo("http://api/v1/items/a%20b");
            await Assert.That(reflected).IsEqualTo(generated);
        }
    }

    /// <summary>Verifies both builders reject a relative route under legacy URL resolution.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task RelativeRoute_LegacyResolution_ThrowsArgumentException()
    {
        using ParityRequestHandler handler = new();
        using var client = HttpClientTestFactory.Create(handler, new(BaseUrl));

        await Assert.That(() => RestService.ForGenerated<IRfcUrlResolutionApi>(client, new()).GetValuesRelative()).Throws<ArgumentException>();
        await Assert.That(static () => RequestBuilder.ForType<IRfcUrlResolutionApi>(new())).Throws<ArgumentException>();
        await Assert.That(handler.Observation).IsNull();
    }

    /// <summary>Verifies a joined query preserves whitespace after non-ASCII text.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QueryCollection_LegacyResolution_PreservesTrailingSpace()
    {
        string?[] values = ["é", null];
        var call = new ParityCall(nameof(IGeneratedParityApi.Ssv), [values], api => api.Ssv(values));

        var generated = await SendGeneratedAsync(call, new());
        var reflected = await SendReflectedAsync(call, new());

        await Assert.That(generated.Uri).IsEqualTo("http://api/v1/ssv?values=%C3%A9%20");
        await Assert.That(reflected).IsEqualTo(generated);
    }

    /// <summary>Verifies path parameters preserve whitespace after non-ASCII text.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PathValue_LegacyResolution_PreservesTrailingSpace()
    {
        var call = new ParityCall(nameof(IGeneratedParityApi.ById), ["é "], static api => api.ById("é "));

        var generated = await SendGeneratedAsync(call, new());
        var reflected = await SendReflectedAsync(call, new());

        await Assert.That(generated.Uri).IsEqualTo("http://api/v1/items/%C3%A9%20");
        await Assert.That(reflected).IsEqualTo(generated);
    }

    /// <summary>Verifies that both builders reject navigation segments in path parameters.</summary>
    /// <param name="resolution">The URL resolution mode.</param>
    /// <param name="isCatchAll">Whether the value goes to a <c>{**path}</c> parameter instead of a single-segment one.</param>
    /// <param name="value">The parameter value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(UrlResolutionMode.RefitLegacy, false, ".")]
    [Arguments(UrlResolutionMode.Rfc3986, false, ".")]
    [Arguments(UrlResolutionMode.RefitLegacy, false, "..")]
    [Arguments(UrlResolutionMode.Rfc3986, false, "..")]
    [Arguments(UrlResolutionMode.RefitLegacy, true, ".")]
    [Arguments(UrlResolutionMode.Rfc3986, true, ".")]
    [Arguments(UrlResolutionMode.RefitLegacy, true, "..")]
    [Arguments(UrlResolutionMode.Rfc3986, true, "..")]
    [Arguments(UrlResolutionMode.RefitLegacy, true, "x/../../admin/secret")]
    [Arguments(UrlResolutionMode.Rfc3986, true, "x/../../admin/secret")]
    [Arguments(UrlResolutionMode.RefitLegacy, true, "a/.")]
    [Arguments(UrlResolutionMode.Rfc3986, true, "a/.")]
    public async Task PathParameters_RejectDotSegments(UrlResolutionMode resolution, bool isCatchAll, string value)
    {
        ParityCall call = isCatchAll
            ? new(nameof(IGeneratedParityApi.CatchAll), [value], api => api.CatchAll(value))
            : new(nameof(IGeneratedParityApi.ById), [value], api => api.ById(value));

        await Assert.That(() => SendGeneratedAsync(call, new() { UrlResolution = resolution })).Throws<ArgumentException>();
        await Assert.That(() => SendReflectedAsync(call, new() { UrlResolution = resolution })).Throws<ArgumentException>();
    }

    /// <summary>Samples calls and settings and asserts both builders send the same request.</summary>
    /// <param name="calls">The generator of calls.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private static Task AssertParityAsync(Gen<ParityCall> calls) =>
        Gen.Select(calls, SettingsGen).SampleAsync(static async (call, settings) =>
        {
            var generated = await SendGeneratedAsync(call, settings());
            var reflected = await SendReflectedAsync(call, settings());

            await Assert.That(reflected).IsEqualTo(generated);
        });

    /// <summary>Builds a generator of calls to a collection method.</summary>
    /// <param name="method">The method name.</param>
    /// <param name="invoke">Calls the method on a client.</param>
    /// <returns>The generator.</returns>
    private static Gen<ParityCall> CollectionCallGen(string method, Func<IGeneratedParityApi, string?[], Task<string>> invoke) =>
        OptionalTextGen.Array[0, MaxElements].Select(values => new ParityCall(method, [values], api => invoke(api, values)));

    /// <summary>Sends a call through the generated client.</summary>
    /// <param name="call">The call.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>What the server observed, or the failure.</returns>
    /// <exception cref="InvalidOperationException">The server observed no request.</exception>
    private static async Task<ObservedRequest> SendGeneratedAsync(ParityCall call, RefitSettings settings)
    {
        using ParityRequestHandler handler = new();
        using var client = HttpClientTestFactory.Create(handler, new(BaseUrl));

        await call.Invoke(RestService.ForGenerated<IGeneratedParityApi>(client, settings));
        return handler.Observation ?? throw new InvalidOperationException(NoObservationMessage);
    }

    /// <summary>Sends a call through the reflection request builder.</summary>
    /// <param name="call">The call.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>What the server observed, or the failure.</returns>
    /// <exception cref="InvalidOperationException">The server observed no request.</exception>
    private static async Task<ObservedRequest> SendReflectedAsync(ParityCall call, RefitSettings settings)
    {
        using ParityRequestHandler handler = new();
        using var client = HttpClientTestFactory.Create(handler, new(BaseUrl));

        var send = RequestBuilder.ForType<IGeneratedParityApi>(settings).BuildRestResultFuncForMethod(call.Method);
        await ReflectionResult.As<Task>(send(client, NullArgument.InArray(call.Arguments)));
        return handler.Observation ?? throw new InvalidOperationException(NoObservationMessage);
    }

    /// <summary>Records the request while its content is open.</summary>
    private sealed class ParityRequestHandler : HttpMessageHandler
    {
        /// <summary>Gets the captured request.</summary>
        internal ObservedRequest? Observation { get; private set; }

        /// <inheritdoc/>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .Select(static header => $"{header.Key.ToUpperInvariant()}: {string.Join("\n", header.Value)}")
                .Order(StringComparer.Ordinal);
            var body = request.Content is { } content
                ? Convert.ToHexString(await content.ReadAsByteArrayAsync(cancellationToken))
                : null;

            var requestUri = await Assert.That(request.RequestUri).IsNotNull();
            Observation = new(request.Method.Method, requestUri.OriginalString, string.Join("\n", headers), body);
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent("ok") };
        }
    }

    /// <summary>One generated call, with the arguments the reflection builder takes.</summary>
    /// <param name="Method">The interface method name.</param>
    /// <param name="Arguments">The arguments, in order.</param>
    /// <param name="Invoke">Calls the generated client.</param>
    private sealed record ParityCall(string Method, object?[] Arguments, Func<IGeneratedParityApi, Task<string>> Invoke)
    {
        /// <inheritdoc/>
        public override string ToString() => $"{Method}({System.Text.Json.JsonSerializer.Serialize(Arguments)})";
    }

    /// <summary>What the test server saw.</summary>
    /// <param name="Method">The HTTP method.</param>
    /// <param name="Uri">The original request URI text.</param>
    /// <param name="Headers">The sorted request and content headers.</param>
    /// <param name="Body">The body bytes in hexadecimal, or null for no content.</param>
    private sealed record ObservedRequest(string Method, string Uri, string Headers, string? Body);
}
