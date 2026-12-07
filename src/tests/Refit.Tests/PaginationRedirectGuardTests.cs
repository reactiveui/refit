// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Text;
using CsCheck;
using Microsoft.Extensions.DependencyInjection;

namespace Refit.Tests;

/// <summary>Checks which transports can send restricted link-pagination requests.</summary>
public sealed class PaginationRedirectGuardTests
{
    /// <summary>The largest fixture page size used to vary the generated request.</summary>
    private const int MaxPageSize = 8;

    /// <summary>The number of items supplied by the fake paging server.</summary>
    private const int ItemCount = 16;

    /// <summary>The local address passed to fake handlers.</summary>
    private static readonly Uri FixtureAddress = new(PagedApiHandler.Origin);

    /// <summary>The maximum time allowed for the loopback requests.</summary>
    private static readonly TimeSpan LoopbackTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Checks that unverified clients send no restricted page requests, while the opt-outs still work.</summary>
    /// <param name="cancellationToken">The token that cancels the test.</param>
    /// <returns>A task that completes after the generated cases have run.</returns>
    [Test]
    public Task GeneratedLinkMethodsRespectTransportRequirements(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int[1, MaxPageSize], Gen.Bool, Gen.Bool, Gen.Bool).SampleAsync(
            async (pageSize, sameOrigin, unrestricted, trustsTransport) =>
            {
                using var server = new PagedApiHandler(ItemCount, pageSize);
                using var client = HttpClientTestFactory.Create(server, FixtureAddress);
                var settings = new RefitSettings { Requests = { PaginationClientDisablesAutomaticRedirects = trustsTransport } };
                var api = RestService.ForGenerated<IGeneratedPagingApi>(client, settings);
                var restricted = sameOrigin ? api.LinkItems() : api.ListedOriginLinkItems();
                var listing = unrestricted ? api.AnyOriginLinkItems() : restricted;

                await using var enumerator = listing.GetAsyncEnumerator(cancellationToken);
                if (unrestricted || trustsTransport)
                {
                    await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
                    await Assert.That(server.Requests.Count).IsEqualTo(1);
                }
                else
                {
                    await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<InvalidOperationException>();
                    await Assert.That(server.Requests.Count).IsEqualTo(0);
                }
            });

    /// <summary>Verifies a factory pipeline checks the actual primary handler even when it is overridden.</summary>
    /// <param name="allowAutoRedirect">Whether the replacement primary advertises automatic redirects.</param>
    /// <param name="trustHandler">Whether the caller has verified the replacement handler.</param>
    /// <param name="cancellationToken">The token that cancels the test.</param>
    /// <returns>A task that completes after the page has been processed.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    public async Task FactoryChecksReplacementPrimaryBeforeSending(bool allowAutoRedirect, bool trustHandler, CancellationToken cancellationToken)
    {
        using var primary = new RecordingPrimaryHandler { AllowAutoRedirect = allowAutoRedirect };
        var services = new ServiceCollection();
        _ = services.AddRefitGeneratedClient<IGeneratedPagingApi>(
                new RefitSettings { Requests = { PaginationClientDisablesAutomaticRedirects = trustHandler } })
            .ConfigureHttpClient(static client => client.BaseAddress = FixtureAddress)
            .ConfigurePrimaryHttpMessageHandler(() => primary);
        await using var provider = services.BuildServiceProvider();
        var api = provider.GetRequiredService<IGeneratedPagingApi>();

        await using var enumerator = api.LinkItems().GetAsyncEnumerator(cancellationToken);
        if (allowAutoRedirect || !trustHandler)
        {
            await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<ApiRequestException>();
            await Assert.That(primary.Requests).IsEqualTo(0);
        }
        else
        {
            await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
            await Assert.That(primary.Requests).IsEqualTo(1);
        }
    }

    /// <summary>Checks ordinary and restricted requests against the same local HTTP redirect.</summary>
    /// <param name="cancellationToken">The token that cancels the test.</param>
    /// <returns>A task that completes after both requests.</returns>
    [Test]
    public async Task DefaultTransportFollowsRedirectsOnlyForOrdinaryRequests(CancellationToken cancellationToken)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        var origin = new UriBuilder(Uri.UriSchemeHttp, endpoint.Address.ToString(), endpoint.Port).Uri;
        using var client = RestService.CreateHttpClient(origin.AbsoluteUri, null);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(LoopbackTimeout);
        await Task.WhenAll(ServeRedirectsAsync(listener, deadline.Token), CheckRedirectResponsesAsync(client, deadline.Token));
    }

    /// <summary>Checks the responses to marked and ordinary requests sharing one client.</summary>
    /// <param name="client">The client configured to use the loopback fixture.</param>
    /// <param name="cancellationToken">The token that cancels HTTP requests.</param>
    /// <returns>A task that completes after both responses have been checked.</returns>
    private static async Task CheckRedirectResponsesAsync(HttpClient client, CancellationToken cancellationToken)
    {
        var start = new Uri("start", UriKind.Relative);
        using var restricted = new HttpRequestMessage(HttpMethod.Get, start);
        PaginationRedirectGuard.Require(client, restricted, trustClient: false);
        using var restrictedResponse = await client.SendAsync(restricted, cancellationToken);
        using var ordinaryResponse = await client.GetAsync(start, cancellationToken);
        await Assert.That(restrictedResponse.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
        await Assert.That(ordinaryResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    /// <summary>Serves two benign redirects and the canonical page on loopback.</summary>
    /// <param name="listener">The loopback listener.</param>
    /// <param name="cancellationToken">The token that cancels the server.</param>
    /// <returns>A task that completes after all replies were sent.</returns>
    private static async Task ServeRedirectsAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        const int requestCount = 3;
        var moved = "HTTP/1.1 302 Found\r\nLocation: /canonical\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray();
        var ok = "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray();
        for (var index = 0; index < requestCount; index++)
        {
            using var connection = await listener.AcceptTcpClientAsync(cancellationToken);
            await using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            var request = await reader.ReadLineAsync(cancellationToken);
            var header = await reader.ReadLineAsync(cancellationToken);
            while (!string.IsNullOrEmpty(header))
            {
                header = await reader.ReadLineAsync(cancellationToken);
            }

            await stream.WriteAsync(request?.StartsWith("GET /canonical ", StringComparison.Ordinal) == true ? ok : moved, cancellationToken);
        }
    }

    /// <summary>A primary handler that records sends without contacting the network.</summary>
    private sealed class RecordingPrimaryHandler : HttpClientHandler
    {
        /// <summary>Gets the number of requests sent through the handler.</summary>
        internal int Requests { get; private set; }

        /// <inheritdoc/>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"items\":[],\"next\":null}", Encoding.UTF8, "application/json"),
                RequestMessage = request,
            });
        }
    }
}
