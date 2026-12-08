// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Refit;

/// <summary>Creates Refit interface implementations.</summary>
#if NET8_0_OR_GREATER
public static partial class RestService
#else
public static class RestService
#endif
{
    /// <summary>Holds registered source-generated implementation factories per interface.</summary>
    internal static readonly ConcurrentDictionary<Type, Func<HttpClient, IRequestBuilder, object>> _generatedFactories =
        new();

    /// <summary>Caches the module-initializer runner so resolving a client allocates no delegate.</summary>
    internal static readonly Action<Type> _generatedRegistrationRunner = RunGeneratedRegistrations;

    /// <summary>Holds source-generated factories that only need settings and avoid request-builder reflection.</summary>
    private static readonly ConcurrentDictionary<Type, Func<HttpClient, RefitSettings, object>> _generatedSettingsFactories =
        new();

    /// <summary>Registers a source-generated Refit implementation factory.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <param name="factory">The generated implementation factory.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void RegisterGeneratedFactory(
        Type refitInterfaceType,
        Func<HttpClient, IRequestBuilder, object> factory)
    {
        ArgumentExceptionHelper.ThrowIfNull(refitInterfaceType);

        ArgumentExceptionHelper.ThrowIfNull(factory);

        _generatedFactories[refitInterfaceType] = factory;
    }

    /// <summary>Registers a source-generated Refit implementation factory.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    /// <param name="factory">The generated implementation factory.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void RegisterGeneratedFactory<T>(Func<HttpClient, IRequestBuilder, T> factory)
    {
        ArgumentExceptionHelper.ThrowIfNull(factory);

        GeneratedFactory<T>.Factory = factory;
        _generatedFactories[typeof(T)] = (client, requestBuilder) => factory(client, requestBuilder) ?? throw GeneratedFactoryReturnedNull(typeof(T));
    }

    /// <summary>Registers a source-generated Refit implementation factory that does not need the reflection request builder.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    /// <param name="factory">The generated implementation factory.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void RegisterGeneratedSettingsFactory<T>(Func<HttpClient, RefitSettings, T> factory)
    {
        ArgumentExceptionHelper.ThrowIfNull(factory);

        GeneratedSettingsFactory<T>.Factory = factory;
        _generatedSettingsFactories[typeof(T)] = (client, settings) => factory(client, settings) ?? throw GeneratedFactoryReturnedNull(typeof(T));
    }

    /// <summary>Registers the reflection fallbacks Refit.Reflection supplies for values the source generator cannot see at compile time.</summary>
    /// <param name="enumMemberValue">Reads the <c>[EnumMember]</c> value of a run-time-typed enum, or returns <see langword="null"/> when none is set.</param>
    /// <param name="flattenFormObject">Flattens a nested or run-time-typed form object into key/value entries.</param>
    /// <param name="createDefaultJsonResolver">Creates System.Text.Json's reflection resolver for options that carry no type metadata.</param>
    /// <remarks>The first registration wins; later calls leave it unchanged. Application code does not call this.</remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void RegisterReflectionFallbacks(
        Func<Type, object, string?> enumMemberValue,
        Func<object, Type, RefitSettings, string?, string?, int, IEnumerable<KeyValuePair<string?, string?>>> flattenFormObject,
        Func<System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver> createDefaultJsonResolver)
    {
        ArgumentExceptionHelper.ThrowIfNull(enumMemberValue);
        ArgumentExceptionHelper.ThrowIfNull(flattenFormObject);
        ArgumentExceptionHelper.ThrowIfNull(createDefaultJsonResolver);

        // Every reflection entry point calls this, so a call after the first must not allocate fallbacks it would discard.
        if (ReflectionHooks.Current is not null)
        {
            return;
        }

        _ = ReflectionHooks.Register(new(enumMemberValue, flattenFormObject, createDefaultJsonResolver));
    }

    /// <summary>Create a source-generated Refit implementation without falling back to reflection.</summary>
    /// <typeparam name="T">Interface to create the implementation for.</typeparam>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <returns>An instance that implements <typeparamref name="T"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no generated implementation is registered for <typeparamref name="T"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by callers.")]
    public static T ForGenerated<T>(HttpClient client) => ForGenerated<T>(client, new());

    /// <summary>Create a source-generated Refit implementation without falling back to reflection.</summary>
    /// <typeparam name="T">Interface to create the implementation for.</typeparam>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <returns>An instance that implements <typeparamref name="T"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no generated implementation is registered for <typeparamref name="T"/>.</exception>
#if NET8_0_OR_GREATER
    [OverloadResolutionPriority(1)]
#endif
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by callers.")]
    public static T ForGenerated<T>(HttpClient client, RefitSettings settings)
    {
        ArgumentExceptionHelper.ThrowIfNull(client);
        ArgumentExceptionHelper.ThrowIfNull(settings);

        if (TryResolveGeneratedClient<T>(client, settings, _generatedRegistrationRunner, out var instance))
        {
            return instance;
        }

        throw MissingGeneratedClient.CreateException(typeof(T));
    }

    /// <summary>Create a source-generated Refit implementation without falling back to reflection.</summary>
    /// <typeparam name="T">Interface to create the implementation for.</typeparam>
    /// <param name="hostUrl">Base address the implementation will use.</param>
    /// <returns>An instance that implements <typeparamref name="T"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no generated implementation is registered for <typeparamref name="T"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by callers.")]
    public static T ForGenerated<T>(string hostUrl) => ForGenerated<T>(hostUrl, new());

    /// <summary>Create a source-generated Refit implementation without falling back to reflection.</summary>
    /// <typeparam name="T">Interface to create the implementation for.</typeparam>
    /// <param name="hostUrl">Base address the implementation will use.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <returns>An instance that implements <typeparamref name="T"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no generated implementation is registered for <typeparamref name="T"/>.</exception>
#if NET8_0_OR_GREATER
    [OverloadResolutionPriority(1)]
#endif
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by callers.")]
    public static T ForGenerated<T>(string hostUrl, RefitSettings settings)
    {
        ArgumentExceptionHelper.ThrowIfNull(settings);

        var client = CreateHttpClient(hostUrl, settings);
        return ForGenerated<T>(client, settings);
    }

    /// <summary>Create a source-generated Refit implementation without falling back to reflection.</summary>
    /// <param name="refitInterfaceType">Interface to create the implementation for.</param>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <returns>An instance that implements <paramref name="refitInterfaceType"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no generated implementation is registered for <paramref name="refitInterfaceType"/>.</exception>
    public static object ForGenerated(
        Type refitInterfaceType,
        HttpClient client,
        RefitSettings settings)
    {
        ArgumentExceptionHelper.ThrowIfNull(refitInterfaceType);
        ArgumentExceptionHelper.ThrowIfNull(client);
        ArgumentExceptionHelper.ThrowIfNull(settings);

        if (TryResolveGeneratedClient(refitInterfaceType, client, settings, _generatedRegistrationRunner, out var instance))
        {
            return instance;
        }

        throw MissingGeneratedClient.CreateException(refitInterfaceType);
    }

    /// <summary>Create a source-generated Refit implementation without falling back to reflection.</summary>
    /// <param name="refitInterfaceType">Interface to create the implementation for.</param>
    /// <param name="hostUrl">Base address the implementation will use.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <returns>An instance that implements <paramref name="refitInterfaceType"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no generated implementation is registered for <paramref name="refitInterfaceType"/>.</exception>
    public static object ForGenerated(
        Type refitInterfaceType,
        string hostUrl,
        RefitSettings settings)
    {
        ArgumentExceptionHelper.ThrowIfNull(settings);

        var client = CreateHttpClient(hostUrl, settings);
        return ForGenerated(refitInterfaceType, client, settings);
    }

    /// <summary>Create an <see cref="HttpClient"/> with <paramref name="hostUrl"/> as the base address.</summary>
    /// <param name="hostUrl">Base address.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the HttpClient.</param>
    /// <returns>A <see cref="HttpClient"/> with the various parameters provided.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="hostUrl"/> is null or whitespace.</exception>
    public static HttpClient CreateHttpClient(string hostUrl, RefitSettings? settings)
    {
#if NET8_0_OR_GREATER
        ArgumentException.ThrowIfNullOrWhiteSpace(hostUrl);
#else
        ArgumentExceptionHelper.ThrowIfNullOrWhiteSpace(hostUrl);
#endif

        var innerHandler = settings?.HttpMessageHandlerFactory?.Invoke() ?? new PaginationTransport();
        if (settings?.AuthorizationHeaderValueGetter is { } authorize)
        {
            innerHandler = new AuthenticatedHttpClientHandler(authorize, innerHandler);
        }

        // Under RFC 3986 resolution the trailing slash is significant (it controls whether a relative path is
        // appended to or replaces the base path), so preserve the host URL as supplied. The legacy mode trims it
        // because it prepends the base path itself.
        var baseAddress = settings?.UrlResolution == UrlResolutionMode.Rfc3986 ? hostUrl : hostUrl.TrimEnd('/');
        var guard = new PaginationRedirectGuard { InnerHandler = innerHandler };
        var client = new HttpClient(guard) { BaseAddress = new(baseAddress) };
        PaginationRedirectGuard.RegisterClient(client);
        return client;
    }

    /// <summary>Runs the generated-factory registrations declared by the assembly that owns a Refit interface.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <remarks>
    /// The generator emits those registrations in a <c>[ModuleInitializer]</c> in the assembly that declares the
    /// interface. The runtime only promises to run a module initializer before the first static field read or method
    /// call in that module, and resolving a client only ever does <c>typeof(T)</c>, which is neither. CoreCLR runs
    /// module initializers eagerly regardless, but Mono - which Blazor WebAssembly runs on - does not, so a lookup can
    /// miss purely because the initializer has not run yet. Forcing the module constructor is safe to repeat, because
    /// a module constructor runs at most once.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void RunGeneratedRegistrations(Type refitInterfaceType) =>
        RuntimeHelpers.RunModuleConstructor(refitInterfaceType.Module.ModuleHandle);

    /// <summary>Resolves a generated implementation, forcing the interface assembly's registrations on a miss.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <param name="runRegistrations">Runs the registrations declared by the interface's assembly.</param>
    /// <param name="instance">The resolved implementation.</param>
    /// <returns><see langword="true"/> when a generated implementation was resolved.</returns>
    internal static bool TryResolveGeneratedClient<T>(
        HttpClient client,
        RefitSettings settings,
        Action<Type> runRegistrations,
        [MaybeNullWhen(false)] out T instance)
    {
        if (TryCreateGeneratedClient(client, settings, out instance))
        {
            return true;
        }

        runRegistrations(typeof(T));

        return TryCreateGeneratedClient(client, settings, out instance);
    }

    /// <summary>Resolves a generated implementation, forcing the interface assembly's registrations on a miss.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <param name="runRegistrations">Runs the registrations declared by the interface's assembly.</param>
    /// <param name="instance">The resolved implementation.</param>
    /// <returns><see langword="true"/> when a generated implementation was resolved.</returns>
    internal static bool TryResolveGeneratedClient(
        Type refitInterfaceType,
        HttpClient client,
        RefitSettings settings,
        Action<Type> runRegistrations,
        [NotNullWhen(true)] out object? instance)
    {
        if (TryCreateGeneratedClient(refitInterfaceType, client, settings, out instance))
        {
            return true;
        }

        runRegistrations(refitInterfaceType);

        return TryCreateGeneratedClient(refitInterfaceType, client, settings, out instance);
    }

    /// <summary>Creates a generated implementation from the registered factories.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <param name="instance">The created implementation.</param>
    /// <returns><see langword="true"/> when a factory was registered.</returns>
    private static bool TryCreateGeneratedClient<T>(HttpClient client, RefitSettings settings, [MaybeNullWhen(false)] out T instance)
    {
        if (TryCreateInlineClient(client, settings, out instance))
        {
            return true;
        }

        if (_generatedFactories.TryGetValue(typeof(T), out var untypedFactory))
        {
            instance = (T)untypedFactory(client, new GeneratedOnlyRequestBuilder(settings));
            return true;
        }

        if (GeneratedFactory<T>.Factory is { } factory)
        {
            instance = factory(client, new GeneratedOnlyRequestBuilder(settings));
            return true;
        }

        instance = default;
        return false;
    }

    /// <summary>Creates a generated implementation from the registered factories.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <param name="instance">The created implementation.</param>
    /// <returns><see langword="true"/> when a factory was registered.</returns>
    private static bool TryCreateGeneratedClient(
        Type refitInterfaceType,
        HttpClient client,
        RefitSettings settings,
        [NotNullWhen(true)] out object? instance)
    {
        if (TryCreateInlineClient(refitInterfaceType, client, settings, out instance))
        {
            return true;
        }

        if (_generatedFactories.TryGetValue(refitInterfaceType, out var factory))
        {
            instance = factory(client, new GeneratedOnlyRequestBuilder(settings));
            return true;
        }

        instance = default;
        return false;
    }

    /// <summary>Creates a generated implementation whose methods all build their requests inline.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <param name="instance">The created implementation.</param>
    /// <returns><see langword="true"/> when a settings factory was registered.</returns>
    private static bool TryCreateInlineClient<T>(HttpClient client, RefitSettings settings, [MaybeNullWhen(false)] out T instance)
    {
        if (GeneratedSettingsFactory<T>.Factory is { } settingsFactory)
        {
            instance = settingsFactory(client, settings);
            return true;
        }

        if (_generatedSettingsFactories.TryGetValue(typeof(T), out var untypedSettingsFactory))
        {
            instance = (T)untypedSettingsFactory(client, settings);
            return true;
        }

        instance = default;
        return false;
    }

    /// <summary>Creates a generated implementation whose methods all build their requests inline.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <param name="client">The <see cref="HttpClient"/> the implementation will use to send requests.</param>
    /// <param name="settings"><see cref="RefitSettings"/> to use to configure the generated client.</param>
    /// <param name="instance">The created implementation.</param>
    /// <returns><see langword="true"/> when a settings factory was registered.</returns>
    private static bool TryCreateInlineClient(
        Type refitInterfaceType,
        HttpClient client,
        RefitSettings settings,
        [NotNullWhen(true)] out object? instance)
    {
        if (_generatedSettingsFactories.TryGetValue(refitInterfaceType, out var settingsFactory))
        {
            instance = settingsFactory(client, settings);
            return true;
        }

        instance = default;
        return false;
    }

    /// <summary>Creates the exception for a generated factory that returned no implementation.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidOperationException GeneratedFactoryReturnedNull(Type refitInterfaceType) =>
        new($"The generated factory for {refitInterfaceType.FullName} returned null.");

    /// <summary>Holds the typed generated factory for a single Refit interface.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    internal static class GeneratedFactory<T>
    {
        /// <summary>Gets or sets the generated implementation factory.</summary>
        internal static Func<HttpClient, IRequestBuilder, T>? Factory { get; set; }
    }

    /// <summary>Holds the typed generated settings factory for a single Refit interface.</summary>
    /// <typeparam name="T">The Refit interface type.</typeparam>
    internal static class GeneratedSettingsFactory<T>
    {
        /// <summary>Gets or sets the generated implementation factory.</summary>
        internal static Func<HttpClient, RefitSettings, T>? Factory { get; set; }
    }
}
