// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace Refit;

/// <summary>Prevents restricted pagination requests from reaching an unverified redirecting transport.</summary>
internal sealed class PaginationRedirectGuard : DelegatingHandler
{
    /// <summary>The request option carrying the redirect requirement and the caller's attestation for opaque transports.</summary>
    private const string RequestKey = "Refit.RestrictedPagination";

    /// <summary>The error for a client that cannot guarantee restricted requests will not redirect.</summary>
    private const string UnverifiedTransportMessage =
        "Restricted link pagination requires a transport without automatic redirects. "
        + "Set AllowAutoRedirect to false and configure RefitSettings.Requests.PaginationClientDisablesAutomaticRedirects for a caller-supplied HttpClient.";

#if NET6_0_OR_GREATER
    /// <summary>The typed option used by modern HTTP request messages.</summary>
    private static readonly HttpRequestOptionsKey<bool> RedirectOption = new(RequestKey);
#endif

    /// <summary>Marks client instances whose handler pipeline includes the guard.</summary>
    private static readonly ConditionalWeakTable<HttpClient, object> GuardedClients = new();

    /// <summary>The marker shared among clients with a redirect guard.</summary>
    private static readonly object GuardedClient = new();

    /// <summary>Marks a client that reaches the guard before reaching its transport.</summary>
    /// <param name="client">The client with a redirect guard.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RegisterClient(HttpClient client) => _ = GuardedClients.GetValue(client, static _ => GuardedClient);

    /// <summary>Marks a page request as requiring a non-redirecting transport.</summary>
    /// <param name="client">The client that will send the request.</param>
    /// <param name="request">The page request to mark, or dispose if the transport is unverified.</param>
    /// <param name="trustClient">Whether the caller has configured the transport to disable automatic redirects.</param>
    /// <exception cref="InvalidOperationException">The transport cannot be verified.</exception>
    internal static void Require(HttpClient client, HttpRequestMessage request, bool trustClient)
    {
        if (!GuardedClients.TryGetValue(client, out _) && !trustClient)
        {
            request.Dispose();
            throw new InvalidOperationException(UnverifiedTransportMessage);
        }

#if NET6_0_OR_GREATER
        request.Options.Set(RedirectOption, trustClient);
#else
        request.Properties[RequestKey] = trustClient;
#endif
    }

    /// <summary>Reads the redirect requirement from a request.</summary>
    /// <param name="request">The request to inspect.</param>
    /// <param name="trustClient">Whether an opaque transport may be trusted for this request.</param>
    /// <returns>Whether automatic redirects must be disabled.</returns>
    internal static bool IsRestricted(HttpRequestMessage request, out bool trustClient)
    {
#if NET6_0_OR_GREATER
        return request.Options.TryGetValue(RedirectOption, out trustClient);
#else
        if (request.Properties.TryGetValue(RequestKey, out var value) && value is bool trust)
        {
            trustClient = trust;
            return true;
        }

        trustClient = false;
        return false;
#endif
    }

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        ShouldBlock(request)
            ? Task.FromException<HttpResponseMessage>(new InvalidOperationException(UnverifiedTransportMessage))
            : base.SendAsync(request, cancellationToken);

#if NET6_0_OR_GREATER
    /// <inheritdoc/>
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        ShouldBlock(request)
            ? throw new InvalidOperationException(UnverifiedTransportMessage)
            : base.Send(request, cancellationToken);
#endif

    /// <summary>Checks the primary transport, skipping delegating handlers.</summary>
    /// <param name="handler">The handler following the guard.</param>
    /// <param name="trustClient">Whether an opaque transport may be trusted.</param>
    /// <returns>Whether the primary transport does not automatically redirect this request.</returns>
    private static bool IsSafeTransport(HttpMessageHandler? handler, bool trustClient)
    {
        while (handler is DelegatingHandler delegating)
        {
            handler = delegating.InnerHandler;
        }

        return handler switch
        {
            PaginationTransport => PaginationTransport.CanSendRestricted,
            HttpClientHandler http => !http.AllowAutoRedirect && (trustClient || http.GetType() == typeof(HttpClientHandler)),
#if NET6_0_OR_GREATER
            SocketsHttpHandler sockets => !sockets.AllowAutoRedirect,
#endif
            _ => trustClient,
        };
    }

    /// <summary>Determines whether a page request requires a redirect policy the pipeline cannot enforce.</summary>
    /// <param name="request">The request to check.</param>
    /// <returns>Whether the transport must not receive this request.</returns>
    private bool ShouldBlock(HttpRequestMessage request) =>
        IsRestricted(request, out var trustClient) && !IsSafeTransport(InnerHandler, trustClient);
}
