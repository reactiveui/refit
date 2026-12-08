// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace Refit.Benchmarks;

/// <summary>Measures how the default factory wraps a transport error with and without a redactor.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
public class TransportExceptionBenchmarks
{
    /// <summary>The transport failure passed to the factory.</summary>
    private readonly HttpRequestException _failure = new("Transport failed.");

    /// <summary>The client settings reused across requests.</summary>
    private RefitSettings? _settings;

    /// <summary>Gets or sets whether the client redacts authorization headers.</summary>
    [Params(false, true)]
    public bool Redact { get; set; }

    /// <summary>Sets up the client exception policy.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _settings = new();
        if (Redact)
        {
            GlobalSetupState.Require(_settings).ExceptionRedactor = static exception => exception.RequestMessage.Headers.Authorization = null;
        }
    }

    /// <summary>Creates a transport exception for the current client policy.</summary>
    /// <returns>The wrapped transport error.</returns>
    [Benchmark]
    public Exception CreateTransportException()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.example/items");
        request.Headers.Authorization = new("Bearer", "sample-token");
        return GlobalSetupState.Require(_settings).TransportExceptionFactory(request, _failure, CancellationToken.None);
    }
}
