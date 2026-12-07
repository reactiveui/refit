// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit;

/// <summary>Uses a separate non-redirecting transport for restricted page requests.</summary>
internal sealed class PaginationTransport : HttpMessageHandler
{
    /// <summary>The primary handler whose cookie container is shared with restricted requests.</summary>
    private readonly HttpClientHandler _ordinaryHandler = new();

    /// <summary>The invoker for ordinary requests.</summary>
    private readonly HttpMessageInvoker _ordinary;

    /// <summary>Serializes restricted transport initialization and disposal.</summary>
    private readonly Lock _gate = new();

    /// <summary>The lazily created invoker for restricted pagination.</summary>
    private HttpMessageInvoker? _restricted;

    /// <summary>Whether the transport has been disposed.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="PaginationTransport"/> class.</summary>
    internal PaginationTransport() => _ordinary = new(_ordinaryHandler, disposeHandler: false);

    /// <summary>Gets whether this platform can disable redirects for a restricted request.</summary>
    internal static bool CanSendRestricted =>
#if NET6_0_OR_GREATER
        !OperatingSystem.IsBrowser();
#else
        true;
#endif

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        SelectInvoker(request).SendAsync(request, cancellationToken);

#if NET6_0_OR_GREATER
    /// <inheritdoc/>
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
        SelectInvoker(request).Send(request, cancellationToken);
#endif

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            HttpMessageInvoker? restricted;
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                restricted = _restricted;
            }

            restricted?.Dispose();
            _ordinary.Dispose();
            _ordinaryHandler.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Throws on a platform where this transport cannot stop the browser from following redirects.</summary>
    /// <exception cref="PlatformNotSupportedException">The platform cannot disable redirect handling.</exception>
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] // Only a browser takes the throwing branch, and the tests cannot run in one.
    private static void ThrowIfRedirectsCannotBeDisabled()
    {
        if (!CanSendRestricted)
        {
            throw new PlatformNotSupportedException("Restricted link pagination requires control over automatic redirects.");
        }
    }

    /// <summary>Selects the invoker that enforces the redirect policy for the request.</summary>
    /// <param name="request">The request to send.</param>
    /// <returns>The invoker that enforces its redirect policy.</returns>
    private HttpMessageInvoker SelectInvoker(HttpRequestMessage request) =>
        PaginationRedirectGuard.IsRestricted(request, out _) ? GetRestrictedInvoker() : _ordinary;

    /// <summary>Gets the non-redirecting invoker, creating it with the ordinary handler's cookies if needed.</summary>
    /// <returns>The invoker for restricted requests.</returns>
    /// <exception cref="PlatformNotSupportedException">The platform cannot disable redirect handling.</exception>
    /// <exception cref="ObjectDisposedException">The transport has been disposed.</exception>
    private HttpMessageInvoker GetRestrictedInvoker()
    {
        ThrowIfRedirectsCannotBeDisabled();

        lock (_gate)
        {
#if NET8_0_OR_GREATER
            ObjectDisposedException.ThrowIf(_disposed, this);
#else
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(PaginationTransport));
            }
#endif

            return _restricted ??= new(
                new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = _ordinaryHandler.CookieContainer });
        }
    }
}
