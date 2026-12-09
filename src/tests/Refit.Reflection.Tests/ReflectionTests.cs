// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Refit.Testing;

namespace Refit.Tests;

/// <summary>Tests that the reflection-based Refit implementation passes the expected attribute providers and types to the URL parameter formatter.</summary>
public sealed class ReflectionTests
{
    /// <summary>The message used when a test interface lacks the method a test looks up.</summary>
    private const string MissingMethodMessage = "The test interface does not declare the method.";

    /// <summary>The base address supplied to the reflection-based Refit service.</summary>
    private const string BaseUrl = "https://foo";

    /// <summary>The base address with a trailing slash used for expected request URLs.</summary>
    private const string BaseUrlWithSlash = "https://foo/";

    /// <summary>The query value exercised by the query parameter tests.</summary>
    private const string QueryValue = "queryValue";

    /// <summary>A constant value to use as a route parameter.</summary>
    private const string RouteValue = "Empty";

    /// <summary>A constant value to use as a route parameter.</summary>
    private const int IntegerValue = 10;

    /// <summary>A constant value to use as a route parameter.</summary>
    private const long LongValue = 10L;

    /// <summary>A Refit interface with many overloaded generic methods.</summary>
    public interface IGenericMethod
    {
        /// <summary>Request with a generic route parameter.</summary>
        /// <typeparam name="T1">Generic type of route parameter.</typeparam>
        /// <param name="value1">Generic route parameter.</param>
        /// <returns>A task that completes when the request finishes.</returns>
        [Get("/{value1}")]
        Task GetGenericParameter<T1>(T1 value1);

        /// <summary>Request with a generic route parameter and additional parameter.</summary>
        /// <typeparam name="T1">Generic type of route parameter.</typeparam>
        /// <param name="value1">Generic route parameter.</param>
        /// <param name="value2">Integer route parameter.</param>
        /// <returns>A task that completes when the request finishes.</returns>
        [Get("/{value1}/{value2}")]
        Task GetGenericParameter<T1>(T1 value1, int value2);

        /// <summary>Request with two generic route parameters.</summary>
        /// <typeparam name="T1">Generic type of first route parameter.</typeparam>
        /// <typeparam name="T2">Generic type of second route parameter.</typeparam>
        /// <param name="value1">First generic route parameter.</param>
        /// <param name="value2">Second generic route parameter.</param>
        /// <returns>A task that completes when the request finishes.</returns>
        [Get("/{value1}/{value2}")]
        Task GetGenericParameter<T1, T2>(T1 value1, T2 value2);
    }

    /// <summary>A generic Refit interface with many overloaded generic methods.</summary>
    /// <typeparam name="TInterface">Generic type of interface.</typeparam>
    public interface IGenericMethodAndInterface<in TInterface>
    {
        /// <summary>Request with a generic route parameter.</summary>
        /// <typeparam name="T1">Generic type of route parameter.</typeparam>
        /// <param name="value1">Generic route parameter.</param>
        /// <returns>A task that completes when the request finishes.</returns>
        [Get("/{value1}")]
        Task GetGenericParameter<T1>(T1 value1);

        /// <summary>Request with a generic route parameter and additional parameter.</summary>
        /// <typeparam name="T1">Generic type of route parameter, constrained to value types.</typeparam>
        /// <param name="value1">Generic route parameter.</param>
        /// <param name="value2">Integer route parameter.</param>
        /// <returns>A task that completes when the request finishes.</returns>
        [Get("/{value1}/{value2}")]
        Task GetGenericParameter<T1>(T1 value1, int value2)
            where T1 : struct;

        /// <summary>Request with two generic route parameters.</summary>
        /// <typeparam name="T1">Generic type of first route parameter, constrained to reference types.</typeparam>
        /// <param name="value1">First generic route parameter.</param>
        /// <param name="value2">Second generic route parameter.</param>
        /// <returns>A task that completes when the request finishes.</returns>
        [Get("/{value1}/{value2}")]
        Task GetGenericParameter<T1>(T1 value1, TInterface value2)
            where T1 : class;
    }

    /// <summary>Verifies a simple string path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [Test]
    public async Task UrlParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/bar"), Reply.Json(nameof(IBasicApi.GetParam)) }, };

        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetParam))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(parameterInfo, typeof(string));
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetParam("bar");
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a derived record path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [Test]
    public async Task DerivedUrlParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/DerivedRecord%20%7B%20Value%20%3D%20Derived%20%7D"), Reply.Json(nameof(IBasicApi.GetDerivedParam)) }, };

        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetDerivedParam))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(parameterInfo, typeof(BaseRecord));
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetDerivedParam(new DerivedRecord("Derived"));
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a record property path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [Test]
    public async Task PropertyParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/propVal"), Reply.Json(nameof(IBasicApi.GetPropertyParam)) }, };

        var propertyInfo = typeof(MyParams).GetProperties()[0];

        var formatter = new TestUrlFormatter(propertyInfo, typeof(string));
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetPropertyParam(new("propVal"));
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a generic path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task GenericParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/genericVal"), Reply.Json(nameof(IBasicApi.GetGenericParam)) }, };

        var methodInfo = typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetGenericParam))
            ?? throw new InvalidOperationException(MissingMethodMessage);
        var stringMethod = methodInfo.MakeGenericMethod(typeof(string));
        var parameterInfo = stringMethod.GetParameters()[0];

        var formatter = new TestUrlFormatter(parameterInfo, typeof(string));
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetGenericParam("genericVal");
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a simple string query parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [Test]
    public async Task QueryParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp
        {
            {
                new RouteMatcher { Method = HttpMethod.Get, Template = BaseUrlWithSlash, ExactQueryParams = [("queryKey", QueryValue)] },
                Reply.Json(nameof(IBasicApi.GetQuery))
            },
        };

        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetQuery))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(parameterInfo, typeof(string));
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetQuery(QueryValue);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a record property query parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [Test]
    public async Task QueryPropertyParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp
        {
            {
                new RouteMatcher { Method = HttpMethod.Get, Template = BaseUrlWithSlash, ExactQueryParams = [("Value", "queryVal")] },
                Reply.Json(nameof(IBasicApi.GetPropertyQuery))
            },
        };

        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetPropertyQuery))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(parameterInfo, typeof(BaseRecord));
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetPropertyQuery(new("queryVal"));
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies the reflection request builder flattens the runtime type's properties, not the declared type's.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <remarks>
    /// The reflection builder calls <c>value.GetType()</c>, so a <see cref="DerivedRecordWithProperty"/> passed through a
    /// <see cref="BaseRecord"/> parameter contributes the derived <c>Name</c> property too. Generated request building
    /// flattens the declared type instead, the way the <c>System.Text.Json</c> source generator does; see
    /// <see cref="QueryObjectFlatteningTests"/>. This test drives the reflection builder directly so it keeps covering
    /// that path even though the generated client no longer routes this method through it.
    /// </remarks>
    [Test]
    public async Task DerivedQueryPropertyParameterShouldBeExpectedReflection()
    {
        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetPropertyQuery))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(
            [parameterInfo, parameterInfo],
            [typeof(BaseRecord), typeof(BaseRecord)]);
        var settings = new RefitSettings { UrlParameterFormatter = formatter };

        var request = await new RequestBuilderImplementation<IBasicApi>(settings)
            .BuildRequestFactoryForMethod(nameof(IBasicApi.GetPropertyQuery))([new DerivedRecordWithProperty("queryName")]);

        await Assert.That(request.RequestUri?.PathAndQuery).IsEqualTo("/?Name=queryName&Value=value");
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a generic query parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task GenericQueryParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp
        {
            {
                new RouteMatcher { Method = HttpMethod.Get, Template = BaseUrlWithSlash, ExactQueryParams = [("queryKey", QueryValue)] },
                Reply.Json(nameof(IBasicApi.GetGenericQuery))
            },
        };

        var methodInfo = typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetGenericQuery))
            ?? throw new InvalidOperationException(MissingMethodMessage);
        var stringMethod = methodInfo.MakeGenericMethod(typeof(string));
        var parameterInfo = stringMethod.GetParameters()[0];

        var formatter = new TestUrlFormatter(parameterInfo, typeof(string));
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetGenericQuery(QueryValue);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies an enumerable query parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [Test]
    public async Task EnumerableQueryParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp
        {
            {
                new RouteMatcher { Method = HttpMethod.Get, Template = BaseUrlWithSlash, ExactQueryParams = [("enums", "k0,k1")] },
                Reply.Json(nameof(IBasicApi.GetEnumerableQuery))
            },
        };

        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetEnumerableQuery))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(
            [parameterInfo, parameterInfo],
            [typeof(IEnumerable<string>), typeof(IEnumerable<string>)]);
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        await service.GetEnumerableQuery(["k0", "k1"]);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a record's enumerable property is formatted as a query parameter with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <remarks>
    /// The reflection builder formats each element with the property's provider and declared type, then formats the
    /// joined string again with the parameter's provider and type. Generated request building now flattens a collection
    /// property inline (see <see cref="QueryObjectFlatteningTests"/>), so this test drives the reflection builder
    /// directly to keep covering the two-pass contract even though the generated client no longer routes it through it.
    /// </remarks>
    [Test]
    public async Task EnumerablePropertyQueryParameterShouldBeExpectedReflection()
    {
        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetEnumerablePropertyQuery))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];
        var propertyInfo = typeof(MyEnumerableParams).GetProperties()[0];

        var formatter = new TestUrlFormatter(
            [propertyInfo, propertyInfo, parameterInfo],
            [typeof(int[]), typeof(int[]), typeof(MyEnumerableParams)]);
        var settings = new RefitSettings { UrlParameterFormatter = formatter };

        _ = await new RequestBuilderImplementation<IBasicApi>(settings)
            .BuildRequestFactoryForMethod(nameof(IBasicApi.GetEnumerablePropertyQuery))([new MyEnumerableParams([0, 1])]);

        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies a dictionary query parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [Test]
    public async Task QueryDictionaryParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp
        {
            {
                new RouteMatcher { Method = HttpMethod.Get, Template = BaseUrlWithSlash, ExactQueryParams = [("key0", "1"), ("key1", "2")] },
                Reply.Json(nameof(IBasicApi.GetDictionaryQuery))
            },
        };

        var methodInfo = await Assert.That(typeof(IBasicApi).GetMethod(nameof(IBasicApi.GetDictionaryQuery))).IsNotNull();
        var parameterInfo = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(
            [typeof(string), typeof(string), parameterInfo, parameterInfo],
            [
                typeof(string),
                typeof(string),
                typeof(IDictionary<string, object>),
                typeof(IDictionary<string, object>)
            ]);
        var service = handler.CreateClient<IBasicApi>(BaseUrl, new RefitSettings { UrlParameterFormatter = formatter });

        const int key1Value = 2;
        var dict = new Dictionary<string, object> { { "key0", 1 }, { "key1", key1Value } };
        await service.GetDictionaryQuery(dict);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies an overloaded generic path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task OverloadedGenericParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/Empty"), Reply.Json(nameof(IGenericMethod.GetGenericParameter)) }, };

        var methodInfo = typeof(IGenericMethod).GetMethod(nameof(IGenericMethod.GetGenericParameter), 1, [Type.MakeGenericMethodParameter(0)])
            ?? throw new InvalidOperationException(MissingMethodMessage);
        var parameterInfo = methodInfo.MakeGenericMethod(typeof(string)).GetParameters()[0];

        var formatter = new TestUrlFormatter(
            [parameterInfo],
            [typeof(string)]);
        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler, UrlParameterFormatter = formatter, };
        var service = RestService.For<IGenericMethod>(BaseUrl, settings);

        await service.GetGenericParameter(RouteValue);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies an overloaded generic path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task OverloadedGenericParameterWithNonGenericShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/Empty/10"), Reply.Json(nameof(IGenericMethod.GetGenericParameter)) }, };

        var methodValue = typeof(IGenericMethod).GetMethod(nameof(IGenericMethod.GetGenericParameter), 1, [Type.MakeGenericMethodParameter(0), typeof(int)])
            ?? throw new InvalidOperationException(MissingMethodMessage);
        var methodInfo = methodValue.MakeGenericMethod(typeof(string));
        var parameterInfo1 = methodInfo.GetParameters()[0];
        var parameterInfo2 = methodInfo.GetParameters()[1];

        var formatter = new TestUrlFormatter(
            [parameterInfo1, parameterInfo2],
            [typeof(string), typeof(int)]);
        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler, UrlParameterFormatter = formatter, };
        var service = RestService.For<IGenericMethod>(BaseUrl, settings);

        await service.GetGenericParameter("Empty", IntegerValue);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies an overloaded generic path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task OverloadedWithTwoGenericParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/Empty/10"), Reply.Json(nameof(IGenericMethod.GetGenericParameter)) }, };

        const int genericParameterCount = 2;
        var methodInfo = typeof(IGenericMethod).GetMethod(nameof(IGenericMethod.GetGenericParameter), genericParameterCount, [Type.MakeGenericMethodParameter(0), Type.MakeGenericMethodParameter(1)])
            ?? throw new InvalidOperationException(MissingMethodMessage);
        methodInfo = methodInfo.MakeGenericMethod(typeof(string), typeof(long));
        var parameterInfo1 = methodInfo.GetParameters()[0];
        var parameterInfo2 = methodInfo.GetParameters()[1];

        var formatter = new TestUrlFormatter(
            [parameterInfo1, parameterInfo2],
            [typeof(string), typeof(long)]);
        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler, UrlParameterFormatter = formatter, };
        var service = RestService.For<IGenericMethod>(BaseUrl, settings);

        await service.GetGenericParameter(RouteValue, LongValue);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies an overloaded generic path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task GenericOverloadedInterfaceWithGenericParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/10"), Reply.Json(nameof(IGenericMethodAndInterface<>.GetGenericParameter)) }, };

        var methodInfo = typeof(IGenericMethodAndInterface<string>).GetMethod(nameof(IGenericMethodAndInterface<>.GetGenericParameter), 1, [Type.MakeGenericMethodParameter(0)])
            ?? throw new InvalidOperationException(MissingMethodMessage);
        methodInfo = methodInfo.MakeGenericMethod(typeof(int));
        var parameterInfo1 = methodInfo.GetParameters()[0];

        var formatter = new TestUrlFormatter(
            [parameterInfo1],
            [typeof(int)]);
        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler, UrlParameterFormatter = formatter, };
        var service = RestService.For<IGenericMethodAndInterface<string>>(BaseUrl, settings);

        await service.GetGenericParameter(IntegerValue);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies an overloaded generic path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task GenericOverloadedInterfaceWithNonGenericShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/10/10"), Reply.Json(nameof(IGenericMethodAndInterface<>.GetGenericParameter)) }, };

        var methodInfo = typeof(IGenericMethodAndInterface<string>).GetMethod(nameof(IGenericMethodAndInterface<>.GetGenericParameter), 1, [Type.MakeGenericMethodParameter(0), typeof(int)])
            ?? throw new InvalidOperationException(MissingMethodMessage);
        methodInfo = methodInfo.MakeGenericMethod(typeof(long));
        var parameterInfo1 = methodInfo.GetParameters()[0];
        var parameterInfo2 = methodInfo.GetParameters()[1];

        var formatter = new TestUrlFormatter(
            [parameterInfo1, parameterInfo2],
            [typeof(long), typeof(int)]);
        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler, UrlParameterFormatter = formatter, };
        var service = RestService.For<IGenericMethodAndInterface<string>>(BaseUrl, settings);

        await service.GetGenericParameter(LongValue, IntegerValue);
        await formatter.AssertNoOutstandingAssertions();
    }

    /// <summary>Verifies an overloaded generic path parameter is formatted with the expected metadata.</summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test interface does not declare the method.</exception>
    [Test]
    public async Task GenericOverloadedInterfaceWithTwoGenericParameterShouldBeExpectedReflection()
    {
        var handler = new StubHttp { { Route.Get("https://foo/10/Empty"), Reply.Json(nameof(IGenericMethodAndInterface<>.GetGenericParameter)) }, };

        var methodInfo = typeof(IGenericMethodAndInterface<string>).GetMethod(
            nameof(IGenericMethodAndInterface<>.GetGenericParameter),
            1,
            [Type.MakeGenericMethodParameter(0), typeof(string)])
            ?? throw new InvalidOperationException(MissingMethodMessage);
        methodInfo = methodInfo.MakeGenericMethod(typeof(string));
        var parameterInfo1 = methodInfo.GetParameters()[0];
        var parameterInfo2 = methodInfo.GetParameters()[1];

        var formatter = new TestUrlFormatter(
            [parameterInfo1, parameterInfo2],
            [typeof(string), typeof(string)]);
        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler, UrlParameterFormatter = formatter, };
        var service = RestService.For<IGenericMethodAndInterface<string>>(BaseUrl, settings);

        await service.GetGenericParameter("10", "Empty");
        await formatter.AssertNoOutstandingAssertions();
    }
}
