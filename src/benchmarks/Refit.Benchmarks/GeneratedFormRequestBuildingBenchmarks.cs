// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Net;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Refit.Benchmarks;

/// <summary>
/// Measures generated request building for form bodies of each shape (flat, nested, collections, dictionaries and
/// enums), for enums in the path and the query, and for the run-time form map a derived nested value falls back to.
/// </summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class GeneratedFormRequestBuildingBenchmarks
{
    /// <summary>The base host address used for requests.</summary>
    private const string Host = "https://api.example.test";

    /// <summary>The number of elements in each collection and dictionary field.</summary>
    private const int ElementCount = 8;

    /// <summary>The age of the flat form body.</summary>
    private const int SampleAge = 36;

    /// <summary>The latitude of every nested position.</summary>
    private const double SampleLatitude = 51.5;

    /// <summary>The longitude of every nested position.</summary>
    private const double SampleLongitude = -0.12;

    /// <summary>The enum collection sent in the query.</summary>
    private static readonly QuerySort[] _sorts = [QuerySort.DateDescending, QuerySort.Name, QuerySort.DateDescending];

    /// <summary>The settings used by the generated client and the run-time form map.</summary>
    private readonly RefitSettings _settings = new(new SystemTextJsonContentSerializer());

    /// <summary>The generated client.</summary>
    private IFormRequestService? _generated;

    /// <summary>The HTTP client used by the generated client.</summary>
    private HttpClient? _client;

    /// <summary>The flat form body.</summary>
    private FormBenchmarkModel? _flat;

    /// <summary>The nested form body.</summary>
    private FormNestedBenchmarkModel? _nested;

    /// <summary>The collection form body.</summary>
    private FormCollectionBenchmarkModel? _collections;

    /// <summary>The dictionary form body.</summary>
    private FormDictionaryBenchmarkModel? _dictionaries;

    /// <summary>The enum form body.</summary>
    private FormEnumBenchmarkModel? _enums;

    /// <summary>Creates the generated client and the form bodies.</summary>
    [GlobalSetup]
    public void Setup()
    {
        ReflectionSupport.EnsureRegistered();
        _client = new(new StaticValueHttpResponseHandler("Ok", HttpStatusCode.OK)) { BaseAddress = new(Host), };
        _generated = RestService.ForGenerated<IFormRequestService>(GlobalSetupState.Require(_client), _settings);

        _flat = new() { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com", Age = SampleAge, Note = null, };
        GlobalSetupState.Require(_flat).Roles.Add("admin");
        GlobalSetupState.Require(_flat).Roles.Add("author");

        _nested = new() { Name = "Ada", Home = CreateAddress("London"), Work = CreateAddress("Paris"), };
        _enums = new() { Primary = QuerySort.DateDescending, Secondary = QuerySort.Name, Fallback = QuerySort.DateDescending, };

        _collections = new();
        _dictionaries = new();
        for (var i = 0; i < ElementCount; i++)
        {
            var name = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"item{i}");
            GlobalSetupState.Require(_collections).Ids.Add(i);
            GlobalSetupState.Require(_collections).Tags.Add(name);
            GlobalSetupState.Require(_collections).Sorts.Add((i & 1) == 0 ? QuerySort.DateDescending : QuerySort.Name);
            GlobalSetupState.Require(_dictionaries).Counts.Add(name, i);
            GlobalSetupState.Require(_dictionaries).Offices.Add(name, CreateAddress(name));
        }
    }

    /// <summary>Disposes the shared HTTP client.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [GlobalCleanup]
    public void Cleanup() => _client?.Dispose();

    /// <summary>Builds and sends a flat form body.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("FormFlat")]
    public Task<HttpResponseMessage> FlatFormAsync() => GlobalSetupState.Require(_generated).FlatAsync(GlobalSetupState.Require(_flat));

    /// <summary>Builds and sends a form body with nested objects.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("FormNested")]
    public Task<HttpResponseMessage> NestedFormAsync() => GlobalSetupState.Require(_generated).NestedAsync(GlobalSetupState.Require(_nested));

    /// <summary>Builds and sends a form body with collection fields.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("FormCollections")]
    public Task<HttpResponseMessage> CollectionFormAsync() => GlobalSetupState.Require(_generated).CollectionsAsync(GlobalSetupState.Require(_collections));

    /// <summary>Builds and sends a form body with dictionary fields.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("FormDictionaries")]
    public Task<HttpResponseMessage> DictionaryFormAsync() => GlobalSetupState.Require(_generated).DictionariesAsync(GlobalSetupState.Require(_dictionaries));

    /// <summary>Builds and sends a form body with enum fields.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("FormEnums")]
    public Task<HttpResponseMessage> EnumFormAsync() => GlobalSetupState.Require(_generated).EnumsAsync(GlobalSetupState.Require(_enums));

    /// <summary>Builds and sends a request with an enum in the path.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("EnumPath")]
    public Task<HttpResponseMessage> EnumPathAsync() => GlobalSetupState.Require(_generated).EnumPathAsync(QuerySort.DateDescending);

    /// <summary>Builds and sends a request with an enum and an enum collection in the query.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("EnumQuery")]
    public Task<HttpResponseMessage> EnumQueryAsync() => GlobalSetupState.Require(_generated).EnumQueryAsync(QuerySort.DateDescending, _sorts);

    /// <summary>Flattens a nested form body through the run-time form map, the path a derived nested value takes.</summary>
    /// <returns>The content media-type length.</returns>
    [Benchmark]
    [BenchmarkCategory("RuntimeFormMap")]
    public int RuntimeFormMapNested()
    {
        using var content = GeneratedRequestRunner.CreateUrlEncodedBodyContent(_settings, GlobalSetupState.Require(_nested));
        return content.Headers.ContentType?.MediaType?.Length ?? 0;
    }

    /// <summary>Creates a nested address.</summary>
    /// <param name="city">The city.</param>
    /// <returns>The address.</returns>
    private static FormAddressBenchmarkModel CreateAddress(string city) =>
        new() { City = city, Zip = "N1 9GU", Sort = QuerySort.DateDescending, Geo = new() { Lat = SampleLatitude, Lon = SampleLongitude, }, };
}
