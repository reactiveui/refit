// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Extensions.DependencyInjection;

namespace Refit;

/// <summary>HTTP message handler wiring shared by the Refit HttpClientFactory registration packages.</summary>
internal static class HttpClientFactoryHandlers
{
    /// <summary>Configures the primary and authorization handlers for a keyed Refit client from its settings.</summary>
    /// <param name="builder">The HTTP client builder to configure.</param>
    /// <param name="settingsResolver">Resolves the settings holder for the keyed client from a service provider.</param>
    internal static void ConfigureKeyedHandlers(
        IHttpClientBuilder builder,
        Func<IServiceProvider, ISettingsFor> settingsResolver)
    {
        _ = builder.ConfigurePrimaryHttpMessageHandler(serviceProvider =>
            settingsResolver(serviceProvider).Settings?.HttpMessageHandlerFactory?.Invoke() ?? GeneratedPaging.CreatePrimaryHandler());

        AddPaginationRedirectGuard(builder);

        _ = builder.ConfigureAdditionalHttpMessageHandlers((handlers, serviceProvider) =>
        {
            if (settingsResolver(serviceProvider).Settings?.AuthorizationHeaderValueGetter is not { } getToken)
            {
                return;
            }

            handlers.Add(new AuthenticatedHttpClientHandler(null, getToken));
        });
    }

    /// <summary>Installs the redirect guard and registers clients that use it.</summary>
    /// <param name="builder">The HTTP client builder to configure.</param>
    internal static void AddPaginationRedirectGuard(IHttpClientBuilder builder)
    {
        _ = builder.AddHttpMessageHandler(GeneratedPaging.CreateRedirectGuard);
        _ = builder.ConfigureHttpClient(GeneratedPaging.RegisterRedirectGuardedClient);
    }

    /// <summary>Builds the inner HTTP message handler from the supplied settings, if any.</summary>
    /// <param name="settings">The Refit settings that may provide a handler factory or auth getter.</param>
    /// <returns>The configured inner handler, or null when none is required.</returns>
    internal static HttpMessageHandler? CreateInnerHandlerIfProvided(RefitSettings? settings)
    {
        HttpMessageHandler? innerHandler = null;
        if (settings is not null)
        {
            if (settings.HttpMessageHandlerFactory is not null)
            {
                innerHandler = settings.HttpMessageHandlerFactory();
            }

            if (settings.AuthorizationHeaderValueGetter is not null)
            {
                innerHandler = new AuthenticatedHttpClientHandler(
                    settings.AuthorizationHeaderValueGetter,
                    innerHandler ?? GeneratedPaging.CreatePrimaryHandler());
            }
        }

        return innerHandler;
    }
}
