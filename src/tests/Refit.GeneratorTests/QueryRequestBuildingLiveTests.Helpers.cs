// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Reflection;
using System.Text;

namespace Refit.GeneratorTests;

/// <summary> Helpers used on any QueryRequestBuildingLiveTests.</summary>
public sealed partial class QueryRequestBuildingLiveTests
{
    /// <summary>Formats every value through the default rules and upper-cases the result.</summary>
    private sealed class UpperCaseUrlParameterFormatter : DefaultUrlParameterFormatter
    {
        /// <inheritdoc/>
        public override string? Format(
            object? value,
            IParameterAttributeProvider attributeProvider,
            Type type) =>
            base.Format(value, attributeProvider, type)?.ToUpperInvariant();
    }

    /// <summary>Captures each outgoing request and returns a fixed JSON string response.</summary>
    private sealed class CapturingHandler : HttpMessageHandler
    {
        /// <summary>The last request sent through the handler.</summary>
        private HttpRequestMessage? _lastRequest;

        /// <summary>Gets the body content captured for the last request, or null.</summary>
        public string? LastContent { get; private set; }

        /// <summary>Takes the last captured request, clearing the slot.</summary>
        /// <returns>The captured request.</returns>
        /// <exception cref="InvalidOperationException">No request has been sent through the handler since the last take.</exception>
        public HttpRequestMessage TakeLastRequest()
        {
            var request = _lastRequest ?? throw new InvalidOperationException("No request was captured.");
            _lastRequest = null;
            return request;
        }

        /// <inheritdoc/>
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            _lastRequest = request;

            // Streamed request bodies are disposed with the request, so snapshot the content here.
            LastContent = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return new(HttpStatusCode.OK) { Content = new StringContent("\"done\"", Encoding.UTF8, "application/json"), };
        }
    }

    /// <summary>Hosts one compiled generated client plus the reflection builder for parity assertions.</summary>
    /// <param name="handler">The capturing message handler.</param>
    /// <param name="client">The HTTP client shared by both request paths.</param>
    /// <param name="interfaceType">The compiled Refit interface type.</param>
    /// <param name="generatedApi">The generated client instance.</param>
    /// <param name="requestBuilder">The reflection request builder for the compiled interface.</param>
    private sealed class LiveQueryHarness(
        CapturingHandler handler,
        HttpClient client,
        Type interfaceType,
        object generatedApi,
        IRequestBuilder requestBuilder) : IDisposable
    {
        /// <summary>The base address the relative request URIs resolve against.</summary>
        private const string BaseAddress = "https://example.test/base/";

        /// <summary>The interface source compiled through the generator for every scenario.</summary>
        private const string ApiSource =
            """
            using System;
            using System.Collections.Generic;
            using System.Runtime.Serialization;
            using System.Threading.Tasks;
            using System.Text.Json.Serialization;
            using Refit;

            namespace Refit.LiveQuery;

            public enum SearchSort
            {
                [EnumMember(Value = "date-desc")]
                DateDescending,
                Name,
            }

            public sealed class CreatePayload
            {
                public string? Name { get; set; }
            }

            public sealed class RouteInfo
            {
                public string? Slug { get; set; }

                public int Version { get; set; }
            }

            public sealed class NestedCustomer
            {
                public string? Id { get; set; }
            }

            public sealed class NestedOrder
            {
                public NestedCustomer? Customer { get; set; }

                public string? Note { get; set; }
            }

            public sealed class RouteToken
            {
                public string? Value { get; set; }

                public override string ToString() => Value ?? string.Empty;
            }

            public sealed class Bounds
            {
                public int Min { get; set; }

                public int Max { get; set; }

                public override string ToString() => Min + ".." + Max;
            }

            public sealed class RangeQuery
            {
                [Query(Format = "g")]
                public Bounds? Window { get; set; }
            }

            // A value-type (struct) query object used through a nullable parameter: exercises flattening the underlying
            // struct's properties through .Value inside the parameter's HasValue guard.
            public struct GeoPoint
            {
                public string? Name { get; set; }

                [Query(Format = "0.00")]
                public double Lat { get; set; }
            }

            // Deliberately not sealed: exercises the concrete (non-sealed) declared-type flatten. The test value is not a
            // subtype, so the declared-type flatten matches the reflection builder's runtime-type flatten exactly.
            public class Facet
            {
                public string? Name { get; set; }

                public int Count { get; set; }
            }

            // The HTTP QUERY method (currently a draft standard): a custom verb attribute carrying a body.
            public sealed class QueryVerbAttribute : HttpMethodAttribute
            {
                public QueryVerbAttribute(string path) : base(path) { }

                public override System.Net.Http.HttpMethod Method => new System.Net.Http.HttpMethod("QUERY");
            }

            public sealed class Item
            {
                public int Id { get; set; }

                public string? Value { get; set; }
            }
            public sealed class Name
            {
                [JsonPropertyName("First Name")]
                public string? FirstName { get; set; }
                public string? LastName { get; set; }
            }

            public interface ILiveQueryApi
            {
                [Get("/search")]
                Task<string> Plain(string q);

                [Get("/token/{token}")]
                Task<string> TokenPath(RouteToken token);

                [Get("/docs/{info.Slug}/rev/{info.Version}")]
                Task<string> DottedPath(RouteInfo info);

                [Get("/tags/{info.Slug}")]
                Task<string> DottedPathResidual(RouteInfo info);

                [Get("/orders/{order.Customer.Id}")]
                Task<string> NestedPath(NestedOrder order);

                [Get("/signin")]
                Task<string> Alias([AliasAs("login")] string user, [AliasAs("kind")] string kind);

                [Get("/multi")]
                Task<string> Multiple(string a, int b, bool c);

                [Get("/nullskip")]
                Task<string> NullSkip(string? a, string b);

                [Get("/fmt")]
                Task<string> Formatted([Query(Format = "0.00")] double price);

                [Get("/csv")]
                Task<string> Csv([Query(CollectionFormat.Csv)] int[] ids);

                [Get("/expand")]
                Task<string> Expanded([Query(CollectionFormat.Multi)] int[] ids);

                [Get("/pipes")]
                Task<string> Pipes([Query(CollectionFormat.Pipes)] string[] values);

                [Get("/list")]
                Task<string> DefaultList(List<int> ids);

                [Get("/enum")]
                Task<string> Sorted(SearchSort sort);

                [Get("/page")]
                Task<string> Paged(int? page);

                [Get("/big")]
                Task<string> Big(long id);

                [Get("/treat")]
                Task<string> Treated([Query(TreatAsString = true)] double raw);

                [Get("/tmpl?fixed=1")]
                Task<string> Templated(string extra);

                [QueryUriFormat(UriFormat.Unescaped)]
                [Get("/soql")]
                Task<string> UnescapedQuery(string q);

                [Get("/range")]
                Task<string> RangeSearch([Query] RangeQuery query);

                [Get("/point")]
                Task<string> NullableStructQuery([Query] GeoPoint? point);

                [Get("/facets")]
                Task<string> Facets(Dictionary<string, Facet> facets);

                [QueryVerb("/documents")]
                Task<string> QueryDocuments([Body] CreatePayload body);

                [QueryVerb("/rows")]
                Task<string> QueryRows([Query] RangeQuery filter);

                [Get("/when")]
                Task<string> When(DateTimeOffset at);

                [Post("/create")]
                Task<string> Create(CreatePayload payload, string tag);

                [Get("/flags")]
                Task<string> Flag([QueryName] string flag);

                [Get("/flags/many")]
                Task<string> Flags([QueryName] string[] flags);

                [Get("/encq")]
                Task<string> EncodedQuery([Encoded] string v);

                [Get("/encp/{id}")]
                Task<string> EncodedPath([Encoded] string id);

                [Get("/cal/{**rest}")]
                Task<string> EncodedRoundTrip([Encoded] string rest);

                [Get("/push/{deviceId}/{notifMsgId?}")]
                Task<string> TrailingOptional(string deviceId, string? notifMsgId);

                [Get("/indexed")]
                Task<string> IndexedSearch([Query(CollectionFormat.Indexed)] List<Item>? items);

                [Get("/indexedListInt")]
                Task<string> IndexedListSearch([Query(CollectionFormat.Indexed)] List<int>? items);

                [Get("/indexedNameWithSerialized")]
                Task<string> indexedNameWithSerialized([Query(CollectionFormat.Indexed)] List<Name> items);

                [Get("/indexedSimpleType")]
                Task<string> IndexedSimpleType([Query(CollectionFormat.Indexed)] Item item);

                [Get("/accounts/{id}/positions")]
                Task<string> CaseDifferingPathAndQuery(int id, [Query][AliasAs("ID")] int? filterId);

                [Get("/accounts/{id}/positions")]
                Task<string> CaseDifferingQueryThenPath([Query][AliasAs("ID")] int? filterId, int id);

                [Get("/accounts/{id}/positions")]
                Task<string> CaseDifferingWithoutQueryAttribute([AliasAs("ID")] int? filterId, int id);

                [Get("/accounts/{group}/{id}/positions/{ID}/repeat/{id}")]
                Task<string> CaseDifferingDualPathPlaceholders(string group, [Query(Format = "D")] int id, [AliasAs("ID")] int positionId);

                [Get("/files/{group}/{**rest}")]
                Task<string> CaseDifferingRoundTripPathAndQuery(string group, [Query][AliasAs("REST")] string? filterRest, [AliasAs("Rest")] string rest);

                [Get("/accounts/{Id}/positions/{ID}")]
                Task<string> CaseDifferingSiblingClaimedByOtherPlaceholder([AliasAs("ID")] int secondId, int id);

                [Get("/accounts/{Id}/positions/{ID}")]
                Task<string> CaseDifferingBareQuerySiblingClaimedByOtherPlaceholder([Query][AliasAs("ID")] int secondId, [Query] int id);

                [Get("/accounts/{id}/positions/{ID}")]
                Task<string> CaseDifferingNonQueryAndBareQueryDualPlaceholders(int id, [Query][AliasAs("ID")] int secondId);

                [Get("/accounts/{id}/positions/{ID}")]
                Task<string> CaseDifferingBareQueryAndNonQueryDualPlaceholders([Query] int id, [AliasAs("ID")] int secondId);

                [Get("/accounts/{Id}/positions/{ID}")]
                Task<string> CaseDifferingFallbackNonQueryAndExactBareQuery(int id, [Query][AliasAs("ID")] int secondId);

                [Get("/accounts/{id}/positions")]
                Task<string> CaseDifferingWhitespaceFormatQuery([Query(Format = " ")][AliasAs("ID")] int? filterId, [AliasAs("Id")] int id);

                [Get("/accounts/{id}/positions")]
                Task<string> CaseDifferingBothQuery([Query][AliasAs("ID")] int? filterId, [Query] int id);

                [Post("/items/{id}")]
                Task<string> CaseDifferingBodyAndRoute([Body] string id, [AliasAs("ID")] int routeId);

                [Get("/tokens/{token}")]
                Task<string> CaseDifferingRouteAndCancellationToken([AliasAs("Token")] string routeToken, System.Threading.CancellationToken token);

                [Get("/tenant/{id}")]
                Task<string> HeaderAndPath([Header("X-Tenant")] string id);

                [Get("/files/{Id}/{**ID}")]
                Task<string> CaseDifferingMixedOrdinaryAndRoundTrip([AliasAs("ID")] string catchAllId, string id);
            }
            """;

        /// <summary>Gets the body content captured for the most recent request, or null.</summary>
        public string? LastCapturedContent => handler.LastContent;

        /// <summary>Compiles the scenario interface and creates the generated and reflection clients.</summary>
        /// <param name="settings">The Refit settings, or null for defaults.</param>
        /// <returns>The live harness.</returns>
        /// <exception cref="InvalidOperationException">The generator output failed to compile.</exception>
        [RequiresUnreferencedCode("Loads a generated assembly and reflects over generated types and members.")]
        public static LiveQueryHarness Create(RefitSettings? settings = null)
        {
            settings ??= new RefitSettings();
            var result = Fixture.RunGenerator(ApiSource, generatedRequestBuilding: true);
            if (!result.CompilesWithoutErrors)
            {
                throw new InvalidOperationException(
                    $"Generated compilation failed: {string.Join(Environment.NewLine, result.CompilationErrors)}");
            }

            var interfaceType = typeof(Refit.LiveQuery.LiveQueryApi.ILiveQueryApi);
            var handler = new CapturingHandler();
            var client = new HttpClient(handler) { BaseAddress = new(BaseAddress) };
            var requestBuilder = RequestBuilder.ForType(interfaceType, settings);
            var generatedApi = RestService.For(interfaceType, client, requestBuilder);
            return new(handler, client, interfaceType, generatedApi, requestBuilder);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            client.Dispose();
            handler.Dispose();
        }

        /// <summary>Creates a compiled scenario enum value from its underlying value.</summary>
        /// <param name="typeName">The compiled enum type's full name.</param>
        /// <param name="value">The underlying enum value.</param>
        /// <returns>The boxed enum value.</returns>
        [RequiresUnreferencedCode("Reflects over generated types and members.")]
        public object CreateEnumValue(string typeName, int value) =>
            Enum.ToObject(GetScenarioType(typeName), value);

        /// <summary>Creates an instance of a compiled scenario type with the given properties assigned.</summary>
        /// <param name="typeName">The compiled type's full name.</param>
        /// <param name="properties">The property name/value pairs to assign.</param>
        /// <returns>The created instance.</returns>
        /// <exception cref="MissingMemberException">The type has no property with one of the given names.</exception>
        [RequiresUnreferencedCode("Reflects over generated types and members.")]
        public object CreateApiValue(string typeName, params (string Name, object? Value)[] properties)
        {
            var type = GetScenarioType(typeName);
            var instance = CreateInstance(type);
            foreach (var (name, value) in properties)
            {
                var property = type.GetProperty(name) ?? throw new MissingMemberException(typeName, name);
                property.SetValue(instance, value);
            }

            return instance;
        }

        /// <summary>Creates a <c>Dictionary&lt;string, TValue&gt;</c> of a compiled scenario value type.</summary>
        /// <param name="valueTypeName">The compiled value type's full name.</param>
        /// <param name="entries">The key/value entries to add.</param>
        /// <returns>The created dictionary.</returns>
        [RequiresUnreferencedCode("Reflects over generated types and members.")]
        [RequiresDynamicCode("Constructs a closed Dictionary type over the compiled scenario value type.")]
        public object CreateStringKeyedDictionary(string valueTypeName, params (string Key, object? Value)[] entries)
        {
            var valueType = GetScenarioType(valueTypeName);
            var dictionaryType = typeof(Dictionary<,>).MakeGenericType(typeof(string), valueType);
            var dictionary = CreateInstance(dictionaryType);
            var add = GetAddMethod(dictionaryType);
            foreach (var (key, value) in entries)
            {
                _ = add.Invoke(dictionary, [key, value]);
            }

            return dictionary;
        }

        /// <summary>Creates a <c>List&lt;TValue&gt;</c> of a compiled scenario value type.</summary>
        /// <param name="valueTypeName">The compiled value type's full name.</param>
        /// <param name="items">The items to add to the list.</param>
        /// <returns>The created list instance.</returns>
        [RequiresUnreferencedCode("Reflects over generated types and members.")]
        [RequiresDynamicCode("Constructs a closed List type over the compiled scenario value type.")]
        public object CreateApiList(string valueTypeName, params object?[] items)
        {
            var valueType = GetScenarioType(valueTypeName);
            var listType = typeof(List<>).MakeGenericType(valueType);
            var list = CreateInstance(listType);
            var add = GetAddMethod(listType);
            foreach (var item in items)
            {
                _ = add.Invoke(list, [item]);
            }

            return list;
        }

        /// <summary>Invokes a method on the generated client and asserts the captured relative URI.</summary>
        /// <param name="methodName">The interface method name.</param>
        /// <param name="args">The argument values.</param>
        /// <param name="expectedPathAndQuery">The expected path and query, or null to skip the assertion.</param>
        /// <returns>The captured request.</returns>
        [RequiresUnreferencedCode("Reflects over generated types and members.")]
        public async Task<HttpRequestMessage> InvokeGeneratedAsync(
            string methodName,
            object?[] args,
            string? expectedPathAndQuery)
        {
            var methodValue = await Assert.That(interfaceType.GetMethod(methodName)).IsNotNull();
            var task = ReflectionResult.As<Task>(methodValue.Invoke(generatedApi, args));
            await task.ConfigureAwait(false);
            var request = handler.TakeLastRequest();
            if (expectedPathAndQuery is not null)
            {
                await Assert.That(request.RequestUri?.PathAndQuery).IsEqualTo(expectedPathAndQuery);
            }

            return request;
        }

        /// <summary>Invokes a method through both request paths and asserts the URIs are identical.</summary>
        /// <param name="methodName">The interface method name.</param>
        /// <param name="args">The argument values.</param>
        /// <param name="expectedPathAndQuery">The expected path and query, or null to only assert parity.</param>
        /// <returns>The request captured from the generated path.</returns>
        [RequiresUnreferencedCode("Reflects over generated types and members.")]
        [RequiresDynamicCode("Builds the reflection request delegate for parity comparison.")]
        public async Task<HttpRequestMessage> AssertParityAsync(
            string methodName,
            object?[] args,
            string? expectedPathAndQuery)
        {
            var generatedRequest = await InvokeGeneratedAsync(methodName, args, expectedPathAndQuery).ConfigureAwait(false);

            var reflectionFunc = requestBuilder.BuildRestResultFuncForMethod(methodName);
            var reflectionTask = ReflectionResult.As<Task>(reflectionFunc(client, NullArgument.InArray(args)));
            await reflectionTask.ConfigureAwait(false);
            var reflectionRequest = handler.TakeLastRequest();

            await Assert.That(generatedRequest.Method).IsEqualTo(reflectionRequest.Method);
            var requestUri = await Assert.That(reflectionRequest.RequestUri).IsNotNull();
            await Assert.That(generatedRequest.RequestUri?.AbsoluteUri)
                .IsEqualTo(requestUri.AbsoluteUri);
            return generatedRequest;
        }

        /// <summary>Creates an instance of a type with its parameterless constructor.</summary>
        /// <param name="type">The type to create.</param>
        /// <returns>The new instance.</returns>
        /// <exception cref="InvalidOperationException">The type produced no instance.</exception>
        [RequiresUnreferencedCode("Creates generated types through reflection.")]
        private static object CreateInstance(Type type) =>
            Activator.CreateInstance(type) ?? throw new InvalidOperationException($"'{type}' produced no instance.");

        /// <summary>Gets the <c>Add</c> method of a closed collection type.</summary>
        /// <param name="collectionType">The collection type.</param>
        /// <returns>The <c>Add</c> method.</returns>
        /// <exception cref="MissingMethodException">The type has no <c>Add</c> method.</exception>
        [RequiresUnreferencedCode("Reflects over generated collection types.")]
        private static MethodInfo GetAddMethod(Type collectionType) =>
            collectionType.GetMethod("Add") ?? throw new MissingMethodException(collectionType.FullName, "Add");

        /// <summary>Gets a type compiled into the scenario assembly.</summary>
        /// <param name="typeName">The type's full name.</param>
        /// <returns>The type.</returns>
        /// <exception cref="TypeLoadException">The assembly has no type with that name.</exception>
        [RequiresUnreferencedCode("Reflects over generated types.")]
        private Type GetScenarioType(string typeName) =>
            interfaceType.Assembly.GetType(typeName, throwOnError: true) ?? throw new TypeLoadException(typeName);
    }
}
