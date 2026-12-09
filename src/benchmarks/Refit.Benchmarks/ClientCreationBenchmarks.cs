// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Net;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Refit.Benchmarks;

/// <summary>Measures creating a generated client through each <c>RestService.For</c> entry point on a shared <see cref="HttpClient"/>.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class ClientCreationBenchmarks
{
    /// <summary>The base host address used for requests.</summary>
    private const string Host = "https://api.example.test";

    /// <summary>The settings every client is created with.</summary>
    private readonly RefitSettings _settings = new(new SystemTextJsonContentSerializer());

    /// <summary>An interface whose generated client builds every request inline, so it is created from settings alone.</summary>
    private readonly Type _inlineInterfaceType = typeof(IPathHeaderRequestService);

    /// <summary>An interface whose generated client is created over a request builder.</summary>
    private readonly Type _builderInterfaceType = typeof(IQueryRequestService);

    /// <summary>The HTTP client shared by every created client.</summary>
    private HttpClient? _client;

    /// <summary>The request builder passed to the builder entry point.</summary>
    private IRequestBuilder? _builder;

    /// <summary>Creates the shared HTTP client and request builder.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _client = new(new StaticValueHttpResponseHandler("Ok", HttpStatusCode.OK)) { BaseAddress = new(Host), };
        _builder = RequestBuilder.ForType(_builderInterfaceType, _settings);
    }

    /// <summary>Disposes the shared HTTP client.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [GlobalCleanup]
    public void Cleanup() => _client?.Dispose();

    /// <summary>Creates an inline client through the generic settings entry point.</summary>
    /// <returns>The created client.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("ForGeneric")]
    public IPathHeaderRequestService ForGenericSettings() => RestService.For<IPathHeaderRequestService>(GlobalSetupState.Require(_client), _settings);

    /// <summary>Creates an inline client through the non-generic settings entry point.</summary>
    /// <returns>The created client.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("ForType")]
    public object ForTypeSettings() => RestService.For(_inlineInterfaceType, GlobalSetupState.Require(_client), _settings);

    /// <summary>Creates a client through the non-generic request builder entry point.</summary>
    /// <returns>The created client.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("ForBuilder")]
    public object ForTypeBuilder() => RestService.For(_builderInterfaceType, GlobalSetupState.Require(_client), GlobalSetupState.Require(_builder));

    /// <summary>Creates an inline client through the generated-only entry point, which never uses reflection.</summary>
    /// <returns>The created client.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [Benchmark]
    [BenchmarkCategory("ForGenerated")]
    public IPathHeaderRequestService ForGenerated() => RestService.ForGenerated<IPathHeaderRequestService>(GlobalSetupState.Require(_client), _settings);
}
