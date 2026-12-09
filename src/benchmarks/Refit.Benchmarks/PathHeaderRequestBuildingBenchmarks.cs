// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Net;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;

namespace Refit.Benchmarks;

/// <summary>Compares generated and reflection request building for path-only and dual path/header parameters.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[ShortRunJob]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.GcVerbose)]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class PathHeaderRequestBuildingBenchmarks
{
    /// <summary>The base host address used for requests.</summary>
    private const string Host = "https://api.example.test";

    /// <summary>The identifier passed to every benchmarked request.</summary>
    private const int Identifier = 42;

    /// <summary>The generated client.</summary>
    private IPathHeaderRequestService? _generated;

    /// <summary>The HTTP client used by both request builders.</summary>
    private HttpClient? _client;

    /// <summary>The cached reflection path-only request delegate.</summary>
    private Func<HttpClient, object[], object?>? _reflectionPathOnly;

    /// <summary>The cached reflection path-and-header request delegate.</summary>
    private Func<HttpClient, object[], object?>? _reflectionPathAndHeader;

    /// <summary>Creates the generated client and cached reflection delegates.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var settings = new RefitSettings();
        _client = new(new StaticValueHttpResponseHandler("Ok", HttpStatusCode.OK)) { BaseAddress = new(Host), };
        _generated = RestService.ForGenerated<IPathHeaderRequestService>(GlobalSetupState.Require(_client), settings);

        var reflectionBuilder = RequestBuilder.ForType<IPathHeaderRequestService>(settings);
        _reflectionPathOnly = reflectionBuilder.BuildRestResultFuncForMethod(
            nameof(IPathHeaderRequestService.PathOnlyAsync));
        _reflectionPathAndHeader = reflectionBuilder.BuildRestResultFuncForMethod(
            nameof(IPathHeaderRequestService.PathAndHeaderAsync));
    }

    /// <summary>Disposes the shared HTTP client.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [GlobalCleanup]
    public void Cleanup() => _client?.Dispose();

    /// <summary>Builds and sends a generated path-only request.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("PathOnly")]
    public Task<HttpResponseMessage> GeneratedPathOnlyAsync() => GlobalSetupState.Require(_generated).PathOnlyAsync(Identifier);

    /// <summary>Builds and sends a reflection path-only request.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("PathOnly")]
    public Task<HttpResponseMessage> ReflectionPathOnlyAsync() =>
        GlobalSetupState.Require(GlobalSetupState.Require(_reflectionPathOnly)(GlobalSetupState.Require(_client), [Identifier]) as Task<HttpResponseMessage>);

    /// <summary>Builds and sends a generated request whose identifier also contributes a header.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark(Baseline = true)]
    [BenchmarkCategory("PathAndHeader")]
    public Task<HttpResponseMessage> GeneratedPathAndHeaderAsync() =>
        GlobalSetupState.Require(_generated).PathAndHeaderAsync(Identifier);

    /// <summary>Builds and sends a reflection request whose identifier also contributes a header.</summary>
    /// <returns>The HTTP response message.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("PathAndHeader")]
    public Task<HttpResponseMessage> ReflectionPathAndHeaderAsync() =>
        GlobalSetupState.Require(GlobalSetupState.Require(_reflectionPathAndHeader)(GlobalSetupState.Require(_client), [Identifier]) as Task<HttpResponseMessage>);
}
