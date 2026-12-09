// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnosers;

namespace Refit.Benchmarks;

/// <summary>Measures local request dispatch through the pagination redirect guard.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
[MemoryDiagnoser]
[EventPipeProfiler(EventPipeProfile.CpuSampling)]
public class PaginationRedirectBenchmarks
{
    /// <summary>The HTTP client with a guard in front of a fixed response handler.</summary>
    private HttpClient? _client;

    /// <summary>Gets or sets whether to mark the request as restricted pagination.</summary>
    [Params(false, true)]
    public bool Restricted { get; set; }

    /// <summary>Creates the HTTP client used throughout the measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var handler = new PaginationRedirectGuard { InnerHandler = new FixedResponseHandler { AllowAutoRedirect = false } };
        _client = new(handler) { BaseAddress = new("https://api.example.com") };
        PaginationRedirectGuard.RegisterClient(GlobalSetupState.Require(_client));
    }

    /// <summary>Disposes the client and its handlers.</summary>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Cleanup() => _client?.Dispose();

    /// <summary>Sends one request through the guard using a non-network primary handler.</summary>
    /// <returns>The status code produced by the handler.</returns>
    [Benchmark]
    public async Task<HttpStatusCode> SendAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "items");
        if (Restricted)
        {
            PaginationRedirectGuard.Require(GlobalSetupState.Require(_client), request, trustClient: true);
        }

        using var response = await GlobalSetupState.Require(_client).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, CancellationToken.None).ConfigureAwait(false);
        return response.StatusCode;
    }

    /// <summary>A non-network primary handler that disables automatic redirection.</summary>
    private sealed class FixedResponseHandler : HttpClientHandler
    {
        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request });
    }
}
