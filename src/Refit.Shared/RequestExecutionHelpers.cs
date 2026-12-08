// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit;

/// <summary>Shared send and response-processing helpers for generated and reflection-built requests.</summary>
internal static partial class RequestExecutionHelpers
{
    /// <summary>The message used when content cannot be deserialized into the requested type.</summary>
    private const string DeserializationErrorMessage = "An error occured deserializing the response.";

    /// <summary>The error message used when the HTTP client has no base address configured.</summary>
    private const string BaseAddressRequiredMessage = "BaseAddress must be set on the HttpClient instance";

#if !NET9_0_OR_GREATER
    /// <summary>Identifies a Refit size-limit failure on frameworks that do not expose HTTP error categories.</summary>
    private const string ResponseLimitFailureKey = "Refit.ResponseLimitFailure";
#endif

    /// <summary>Throws when a client cannot build relative generated requests.</summary>
    /// <param name="client">The HTTP client to inspect.</param>
    /// <exception cref="InvalidOperationException">Thrown when no base address is configured.</exception>
    internal static void ThrowIfBaseAddressMissing(HttpClient client)
    {
        if (client.BaseAddress is not null)
        {
            return;
        }

        throw new InvalidOperationException(BaseAddressRequiredMessage);
    }

    /// <summary>Gets the path of the client's base address.</summary>
    /// <param name="client">The HTTP client to inspect.</param>
    /// <returns>The absolute path of the base address.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no base address is configured.</exception>
    internal static string GetRequiredBasePath(HttpClient client) =>
        client.BaseAddress?.AbsolutePath ?? throw new InvalidOperationException(BaseAddressRequiredMessage);

    /// <summary>Builds the token a request runs against, applying a per-call timeout on top of the effective token.</summary>
    /// <param name="timeoutMilliseconds">The per-call timeout in milliseconds; values that are not positive disable it.</param>
    /// <param name="cancellationToken">The already-resolved effective cancellation token for the request.</param>
    /// <returns>The token the request should run against, and the timeout source to dispose once the request completes
    /// (null when no timeout was applied).</returns>
    internal static (CancellationToken Token, CancellationTokenSource? TimeoutSource) CreateTimeoutToken(
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        if (timeoutMilliseconds <= 0)
        {
            return (cancellationToken, null);
        }

        var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeoutMilliseconds);
        return (timeoutSource.Token, timeoutSource);
    }

    /// <summary>Sends a request with no response body, throwing on HTTP errors.</summary>
    /// <param name="client">The HTTP client to send with.</param>
    /// <param name="request">The request message.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="bufferBody">Whether request content should be buffered before sending.</param>
    /// <param name="applyAuthorizationHeader">Whether to apply the configured authorization getter before sending.</param>
    /// <param name="timeoutMilliseconds">The per-call timeout in milliseconds; values that are not positive disable it.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>A task that completes when the request finishes.</returns>
    internal static async Task SendVoidAsync(
        HttpClient client,
        HttpRequestMessage request,
        RefitSettings settings,
        bool bufferBody,
        bool applyAuthorizationHeader,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        var (token, timeoutSource) = CreateTimeoutToken(timeoutMilliseconds, cancellationToken);
        try
        {
            if (bufferBody && request.Content is not null)
            {
                await request.Content.LoadIntoBufferAsync(token).ConfigureAwait(false);
            }

            await CaptureRequestContentAsync(request, settings, token).ConfigureAwait(false);

            if (applyAuthorizationHeader)
            {
                await AddAuthorizationHeaderFromGetterAsync(request, settings, token)
                    .ConfigureAwait(false);
            }

            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);

            var (bodyToken, bodyDeadline) = CreateResponseBodyDeadline(settings, token);
            Exception? exception;
            try
            {
                exception = await settings.Exceptions.CreateExceptionAsync(response, bodyToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException ex) when (IsResponseBodyDeadline(bodyDeadline, token))
            {
                throw CreateResponseBodyTimeoutException(settings, ex);
            }
            finally
            {
                bodyDeadline?.Dispose();
            }

            if (exception is null)
            {
                return;
            }

            throw exception;
        }
        finally
        {
            timeoutSource?.Dispose();
        }
    }

    /// <summary>Buffers, sends, and processes the response for a request.</summary>
    /// <typeparam name="T">The result type returned to the caller.</typeparam>
    /// <typeparam name="TBody">The deserialized body type for API response wrappers.</typeparam>
    /// <param name="client">The HTTP client to send with.</param>
    /// <param name="request">The request message.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="options">The send and response-processing options.</param>
    /// <param name="timeoutMilliseconds">The per-call timeout in milliseconds; values that are not positive disable it.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>The deserialized or wrapped response.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Maintainability",
        "SST1442:A function has too many direct branch points",
        Justification = "This is Refit's shared response state machine; keeping it centralized avoids duplicated generated/reflection hot paths.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "TBody is intentionally passed explicitly by generated and reflection callers for ApiResponse<T> body deserialization.")]
    internal static async Task<T?> SendAndProcessResponseAsync<T, TBody>(
        HttpClient client,
        HttpRequestMessage request,
        RefitSettings settings,
        RequestExecutionOptions options,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        var (token, timeoutSource) = CreateTimeoutToken(timeoutMilliseconds, cancellationToken);
        HttpResponseMessage? response = null;
        HttpContent? content = null;
        CancellationTokenSource? bodyDeadline = null;
        var disposeResponse = true;
        try
        {
            await PrepareRequestAsync(request, settings, options, token).ConfigureAwait(false);

            var sendResult = await SendOrCaptureExceptionAsync<T, TBody>(client, request, settings, options.IsApiResponse, token)
                .ConfigureAwait(false);

            // A send that produced a response always carries it.
            if (!sendResult.HasResponse || sendResult.Response is null)
            {
                return sendResult.FailureResult;
            }

            response = sendResult.Response;
            content = EnsureResponseContent(response);
            (var bodyToken, bodyDeadline) = CreateResponseBodyDeadline(settings, token);
            var exception = typeof(T) != typeof(HttpResponseMessage)
                ? await settings.Exceptions.CreateExceptionAsync(response, bodyToken).ConfigureAwait(false)
                : null;

            // A non-ApiResponse error hands ownership of the response to the thrown exception, so it must outlive this scope.
            if (!options.IsApiResponse && exception is not null)
            {
                disposeResponse = false;
            }

            // The caller reads a returned response, content or stream itself, so only a body Refit reads has the deadline.
            var result = await DispatchResponseAsync<T, TBody>(request, response, content, settings, options, exception, options.ShouldDisposeResponse ? bodyToken : token)
                .ConfigureAwait(false);
            disposeResponse = options.ShouldDisposeResponse;
            return result;
        }
        catch (OperationCanceledException ex) when (IsResponseBodyDeadline(bodyDeadline, token))
        {
            throw CreateResponseBodyTimeoutException(settings, ex);
        }
        finally
        {
            if (disposeResponse)
            {
                response?.Dispose();
                content?.Dispose();
            }

            bodyDeadline?.Dispose();
            timeoutSource?.Dispose();
        }
    }

    /// <summary>Starts the deadline for reading a response body, linked to the request's token.</summary>
    /// <param name="settings">The Refit settings that hold <see cref="RefitSettings.ResponseBodyTimeout"/>.</param>
    /// <param name="cancellationToken">The request's token.</param>
    /// <returns>The token body reads run against, and the deadline source to dispose (null when no deadline applies).</returns>
    internal static (CancellationToken Token, CancellationTokenSource? Deadline) CreateResponseBodyDeadline(
        RefitSettings settings,
        CancellationToken cancellationToken) =>
        settings.ResponseBodyTimeout is { } timeout
            ? CreateTimeoutToken((int)timeout.TotalMilliseconds, cancellationToken)
            : (cancellationToken, null);

    /// <summary>Gets whether a cancellation came from the response body deadline rather than from the caller.</summary>
    /// <param name="bodyDeadline">The body deadline source, or <see langword="null"/> when none was started.</param>
    /// <param name="cancellationToken">The request's own token.</param>
    /// <returns><see langword="true"/> when the deadline passed and the request itself was not cancelled.</returns>
    internal static bool IsResponseBodyDeadline(CancellationTokenSource? bodyDeadline, CancellationToken cancellationToken) =>
        bodyDeadline is { IsCancellationRequested: true } && !cancellationToken.IsCancellationRequested;

    /// <summary>Creates the exception thrown when a response body is not read before its deadline.</summary>
    /// <param name="settings">The Refit settings that hold <see cref="RefitSettings.ResponseBodyTimeout"/>.</param>
    /// <param name="cancellation">The cancellation the deadline caused.</param>
    /// <returns>A <see cref="TaskCanceledException"/> wrapping a <see cref="TimeoutException"/>, matching how <see cref="HttpClient"/> reports its own timeout.</returns>
    internal static TaskCanceledException CreateResponseBodyTimeoutException(RefitSettings settings, OperationCanceledException cancellation)
    {
        var message =
            $"The response body was not read within {settings.ResponseBodyTimeout}. "
            + $"Raise {nameof(RefitSettings)}.{nameof(RefitSettings.ResponseBodyTimeout)}, or set it to null to remove the deadline.";
        return new(message, new TimeoutException(message, cancellation));
    }

    /// <summary>Sends a request and streams the response body into a sequence, throwing on HTTP errors.</summary>
    /// <typeparam name="T">The element type yielded to the caller.</typeparam>
    /// <param name="client">The HTTP client to send with.</param>
    /// <param name="request">The request message; disposed when streaming completes.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="applyAuthorizationHeader">Whether to apply the configured authorization getter before sending.</param>
    /// <param name="timeoutMilliseconds">The per-call timeout in milliseconds; values that are not positive disable it.</param>
    /// <param name="cancellationToken">A token to cancel streaming.</param>
    /// <returns>An asynchronous sequence of deserialized elements.</returns>
    /// <exception cref="NotSupportedException">The serializer configured on <paramref name="settings"/> does not implement <see cref="IStreamingContentSerializer"/>.</exception>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by generated and reflection callers.")]
    internal static IAsyncEnumerable<T?> StreamResponseAsync<T>(
        HttpClient client,
        HttpRequestMessage request,
        RefitSettings settings,
        bool applyAuthorizationHeader,
        int timeoutMilliseconds,
        CancellationToken cancellationToken)
    {
        if (settings.ContentSerializer is not IStreamingContentSerializer streamingSerializer)
        {
            request.Dispose();
            throw new NotSupportedException(
                $"The configured {nameof(IHttpContentSerializer)} does not support streaming responses. Implement {nameof(IStreamingContentSerializer)} to return an IAsyncEnumerable<T>.");
        }

        var (token, timeoutSource) = CreateTimeoutToken(timeoutMilliseconds, cancellationToken);

        return StreamResponseIteratorAsync<T>(
            client,
            request,
            settings,
            streamingSerializer,
            applyAuthorizationHeader,
            timeoutSource,
            token);
    }

    /// <summary>Populates an empty Authorization header through the configured token getter, removing the header when the getter returns an empty token.</summary>
    /// <param name="request">The request to modify.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="cancellationToken">A token to cancel the token getter.</param>
    /// <returns>A task that completes when the header has been updated.</returns>
    internal static async Task AddAuthorizationHeaderFromGetterAsync(
        HttpRequestMessage request,
        RefitSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.AuthorizationHeaderValueGetter is null)
        {
            return;
        }

        var auth = request.Headers.Authorization;
        if (auth is null || !string.IsNullOrWhiteSpace(auth.Parameter))
        {
            return;
        }

        var token = await settings.AuthorizationHeaderValueGetter(request, cancellationToken)
            .ConfigureAwait(false);

        // An empty token means "no credentials for this request": drop the header rather than
        // sending a blank `Authorization: <scheme>` value.
        request.Headers.Authorization = string.IsNullOrWhiteSpace(token)
            ? null
            : new(auth.Scheme, token);
    }

    /// <summary>
    /// Buffers the request body into a string before sending and stashes it on the request options so a failed
    /// request can expose it via <see cref="ApiExceptionBase.RequestContent"/>. No-op unless
    /// <see cref="RefitSettings.CaptureRequestContent"/> is enabled and the request has content.
    /// </summary>
    /// <param name="request">The request whose body should be captured.</param>
    /// <param name="settings">The Refit settings controlling capture.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>A task that completes once the body has been captured.</returns>
    internal static async Task CaptureRequestContentAsync(
        HttpRequestMessage request,
        RefitSettings settings,
        CancellationToken cancellationToken)
    {
        if (!settings.CaptureRequestContent || request.Content is null)
        {
            return;
        }

#if NET6_0_OR_GREATER
        var captured = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
#else
        _ = cancellationToken;
        var captured = await request.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif

        GeneratedRequestRunner.AddRequestProperty(
            request,
            HttpRequestMessageOptions.RequestContent,
            captured);
    }

    /// <summary>Returns the response content, substituting empty content when the response has none.</summary>
    /// <param name="response">The response whose content is read.</param>
    /// <returns>The response content, or empty content when none is present.</returns>
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] // Content is non-null in the BCL on every supported runtime, so the fallback branch is unreachable.
    internal static HttpContent EnsureResponseContent(HttpResponseMessage response)
    {
        var content = response.Content ?? new StringContent(string.Empty);
        MaterializeContentLength(content);
        return content;
    }

    /// <summary>Materializes the <c>Content-Length</c> header before the content is buffered or disposed so reading
    /// <see cref="System.Net.Http.Headers.HttpContentHeaders.ContentLength"/> after disposal returns the original header
    /// value (or <see langword="null"/> when absent) instead of throwing <see cref="ObjectDisposedException"/>.</summary>
    /// <param name="content">The response content whose <c>Content-Length</c> header should be materialized.</param>
    internal static void MaterializeContentLength(HttpContent? content)
    {
        if (content is not null && !content.Headers.ContentLength.HasValue)
        {
            content.Headers.ContentLength = null;
        }
    }

    /// <summary>Buffers the request body and applies the authorization header when the options request it.</summary>
    /// <param name="request">The request message to prepare.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="options">The send and response-processing options.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>A task that completes once the request has been prepared.</returns>
    internal static async Task PrepareRequestAsync(
        HttpRequestMessage request,
        RefitSettings settings,
        RequestExecutionOptions options,
        CancellationToken cancellationToken)
    {
        if (options.BufferBody && request.Content is not null)
        {
            await request.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
        }

        await CaptureRequestContentAsync(request, settings, cancellationToken).ConfigureAwait(false);

        if (!options.ApplyAuthorizationHeader)
        {
            return;
        }

        await AddAuthorizationHeaderFromGetterAsync(request, settings, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Sends the request, capturing a transport failure as an API response when required.</summary>
    /// <typeparam name="T">The result type returned to the caller.</typeparam>
    /// <typeparam name="TBody">The deserialized body type for API response wrappers.</typeparam>
    /// <param name="client">The HTTP client to send with.</param>
    /// <param name="request">The request message.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="isApiResponse">Whether the result type is an API response wrapper.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>The send result.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "TBody is intentionally passed explicitly by callers for ApiResponse<T> failure wrapping.")]
    internal static async Task<SendResult<T>> SendOrCaptureExceptionAsync<T, TBody>(
        HttpClient client,
        HttpRequestMessage request,
        RefitSettings settings,
        bool isApiResponse,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            return SendResult<T>.FromResponse(response);
        }
        catch (Exception ex)
        {
            var transportException = settings.TransportExceptionFactory(request, ex, cancellationToken);
            if (transportException is ApiExceptionBase apiExceptionBase)
            {
                if (!isApiResponse)
                {
                    throw apiExceptionBase;
                }

                var failure = ApiResponse.Create<T, TBody>(
                    request,
                    null,
                    default,
                    settings,
                    apiExceptionBase);
                return SendResult<T>.FromFailure(failure);
            }

            throw Rethrow(transportException);
        }
    }

    /// <summary>Rethrows an exception preserving its original stack trace; never returns normally.</summary>
    /// <param name="exception">The exception to rethrow.</param>
    /// <returns>Never returns; the return type only lets callers write <c>throw Rethrow(...)</c> as a terminator.</returns>
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage] // The trailing return is unreachable: ExceptionDispatchInfo.Throw() always throws first.
    internal static Exception Rethrow(Exception exception)
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception).Throw();
        return exception;
    }

    /// <summary>Turns a received response into the caller's result: an API-response wrapper, a thrown error, or a deserialized value.</summary>
    /// <typeparam name="T">The result type returned to the caller.</typeparam>
    /// <typeparam name="TBody">The deserialized body type for API response wrappers.</typeparam>
    /// <param name="request">The request message.</param>
    /// <param name="response">The response message.</param>
    /// <param name="content">The response content.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="options">The send and response-processing options.</param>
    /// <param name="exception">The exception produced by the exception factory, if any.</param>
    /// <param name="cancellationToken">A token to cancel the request.</param>
    /// <returns>The deserialized or wrapped response.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "TBody is intentionally passed explicitly by generated and reflection callers for ApiResponse<T> body deserialization.")]
    internal static async Task<T?> DispatchResponseAsync<T, TBody>(
        HttpRequestMessage request,
        HttpResponseMessage response,
        HttpContent content,
        RefitSettings settings,
        RequestExecutionOptions options,
        Exception? exception,
        CancellationToken cancellationToken)
    {
        if (options.IsApiResponse)
        {
            return await BuildApiResponseAsync<T, TBody>(
                    request,
                    response,
                    content,
                    settings,
                    exception,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        if (exception is not null)
        {
            throw exception;
        }

        return await DeserializeOrThrowAsync<T>(
                request,
                response,
                content,
                settings,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Builds an API response, deserializing content unless an earlier error exists.</summary>
    /// <typeparam name="T">The result type returned to the caller.</typeparam>
    /// <typeparam name="TBody">The deserialized body type.</typeparam>
    /// <param name="request">The request message.</param>
    /// <param name="response">The response message.</param>
    /// <param name="content">The response content.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="existingException">An exception already produced by the exception factory, if any.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The constructed API response.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "TBody is intentionally passed explicitly by callers for ApiResponse<T> body deserialization.")]
    internal static async ValueTask<T?> BuildApiResponseAsync<T, TBody>(
        HttpRequestMessage request,
        HttpResponseMessage response,
        HttpContent content,
        RefitSettings settings,
        Exception? existingException,
        CancellationToken cancellationToken)
    {
        var exception = existingException;
        var body = default(TBody);

        try
        {
            body =
                exception is null
                    ? await DeserializeContentAsync<TBody>(request, response, content, settings, cancellationToken)
                        .ConfigureAwait(false)
                    : default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            exception = await CreateDeserializationExceptionAsync(request, response, settings, ex, cancellationToken)
                .ConfigureAwait(false);
        }

        return ApiResponse.Create<T, TBody>(
            request,
            response,
            body,
            settings,
            exception as ApiException);
    }

    /// <summary>Deserializes the response content, throwing a wrapped exception on failure.</summary>
    /// <typeparam name="T">The result type returned to the caller.</typeparam>
    /// <param name="request">The request message.</param>
    /// <param name="response">The response message.</param>
    /// <param name="content">The response content.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The deserialized result.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Callers intentionally close the result type; type inference is not part of this helper contract.")]
    internal static async ValueTask<T?> DeserializeOrThrowAsync<T>(
        HttpRequestMessage request,
        HttpResponseMessage response,
        HttpContent content,
        RefitSettings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            return await DeserializeContentAsync<T>(request, response, content, settings, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (settings.DeserializationExceptionFactory is not null)
            {
                var customEx = await settings
                    .DeserializationExceptionFactory(response, ex)
                    .ConfigureAwait(false);
                if (customEx is not null)
                {
                    throw customEx;
                }

                return default;
            }

            throw await ApiException.CreateWithContentAsync(
                DeserializationErrorMessage,
                request,
                request.Method,
                response,
                settings,
                ex,
                cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Produces a wrapped deserialization exception using the configured factory or default behavior.</summary>
    /// <param name="request">The request message.</param>
    /// <param name="response">The response message.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="exception">The original exception.</param>
    /// <param name="cancellationToken">A token to cancel reading error content.</param>
    /// <returns>The wrapped exception, or null when a configured factory returns null.</returns>
    internal static async ValueTask<Exception?> CreateDeserializationExceptionAsync(
        HttpRequestMessage request,
        HttpResponseMessage response,
        RefitSettings settings,
        Exception exception,
        CancellationToken cancellationToken) =>
        settings.DeserializationExceptionFactory is not null
            ? await settings.DeserializationExceptionFactory(response, exception)
                .ConfigureAwait(false)
            : await ApiException.CreateWithContentAsync(
                DeserializationErrorMessage,
                request,
                request.Method,
                response,
                settings,
                exception,
                cancellationToken).ConfigureAwait(false);

    /// <summary>Deserializes the response content into the requested type.</summary>
    /// <typeparam name="T">The type to deserialize into.</typeparam>
    /// <param name="request">The request message, which can carry explicit JSON type metadata for the reply.</param>
    /// <param name="response">The response message.</param>
    /// <param name="content">The response content.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The deserialized value, or default when there is no content.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Callers intentionally close the result type; type inference is not part of this helper contract.")]
    internal static async ValueTask<T?> DeserializeContentAsync<T>(
        HttpRequestMessage request,
        HttpResponseMessage response,
        HttpContent content,
        RefitSettings settings,
        CancellationToken cancellationToken)
    {
        if (typeof(T) == typeof(HttpResponseMessage))
        {
            return (T)(object)response;
        }

        if (typeof(T) == typeof(HttpContent))
        {
            return (T)(object)content;
        }

        if (typeof(T) == typeof(Stream))
        {
            var stream = (object)
                await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return (T)stream;
        }

        if (typeof(T) == typeof(string))
        {
            var text = await ReadTextResponseAsync(content, settings.MaxResponseContentLength, cancellationToken)
                .ConfigureAwait(false);
            return (T)(object)text;
        }

        return await DeserializeSerializedContentAsync<T>(
                request,
                response,
                content,
                settings,
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Buffers and deserializes serialized content via the configured serializer.</summary>
    /// <typeparam name="T">The type to deserialize into.</typeparam>
    /// <param name="request">The request message, which can carry explicit JSON type metadata for the reply.</param>
    /// <param name="response">The response message.</param>
    /// <param name="content">The response content.</param>
    /// <param name="settings">The Refit settings to use.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The deserialized value, or default when there is no content.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Callers intentionally close the result type; type inference is not part of this helper contract.")]
    internal static async ValueTask<T?> DeserializeSerializedContentAsync<T>(
        HttpRequestMessage request,
        HttpResponseMessage response,
        HttpContent content,
        RefitSettings settings,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
        {
            return default;
        }

        Exception? bufferingException = null;
        if (settings.MaxResponseContentLength is { } maxBytes)
        {
            var stream = await BufferResponseContentAsync(content, maxBytes, cancellationToken).ConfigureAwait(false);
            if (content.Headers.ContentLength == 0 && stream is { CanSeek: true, Length: 0 })
            {
                return default;
            }
        }
        else if (content.Headers.ContentLength == 0)
        {
            return default;
        }
        else
        {
            bufferingException = await TryBufferContentAsync(content, cancellationToken).ConfigureAwait(false);
        }

        try
        {
#if NET8_0_OR_GREATER
            return RequestJsonTypeInfo.Get<T>(request) is { } typeInfo
                ? await RequestSerialization.RequireJsonTypeInfoSerializer(settings)
                    .FromHttpContentAsync(content, typeInfo, cancellationToken)
                    .ConfigureAwait(false)
                : await settings.ContentSerializer
                    .FromHttpContentAsync<T>(content, cancellationToken)
                    .ConfigureAwait(false);
#else
            _ = request;
            return await settings.ContentSerializer
                .FromHttpContentAsync<T>(content, cancellationToken)
                .ConfigureAwait(false);
#endif
        }
        catch (Exception) when (bufferingException is not null && !cancellationToken.IsCancellationRequested)
        {
            throw Rethrow(bufferingException);
        }
    }

    /// <summary>Checks whether retrying the response read would repeat a size-limit failure.</summary>
    /// <param name="content">The response content.</param>
    /// <param name="settings">The client settings.</param>
    /// <param name="exception">The original deserialization exception.</param>
    /// <returns>Whether error capture should skip the body.</returns>
    internal static bool IsResponseBufferLimitFailure(HttpContent content, RefitSettings settings, Exception? exception) =>
        exception is not null && (content.Headers.ContentLength > settings.MaxResponseContentLength
#if NET9_0_OR_GREATER
            || exception is HttpRequestException { HttpRequestError: HttpRequestError.ConfigurationLimitExceeded }
#else
            || (exception is HttpRequestException && exception.Data[ResponseLimitFailureKey] is true)
#endif
        );

    /// <summary>Attempts to buffer content into memory, returning any exception thrown while buffering when
    /// <paramref name="cancellationToken"/> has not been requested so callers can surface it if the subsequent
    /// serializer read fails.</summary>
    /// <param name="content">The content to buffer.</param>
    /// <param name="cancellationToken">A token to cancel buffering.</param>
    /// <returns>The exception thrown while buffering when <paramref name="cancellationToken"/> was not requested, or
    /// <see langword="null"/> when buffering succeeded.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> has been requested.</exception>
    /// <remarks>
    /// Buffering is best-effort: if <c>LoadIntoBufferAsync</c> fails on a custom <see cref="HttpContent"/> whose stream
    /// remains readable, the serializer can still succeed. When <c>LoadIntoBufferAsync</c> fails mid-stream on a
    /// network response, however, the underlying stream is already consumed and <c>FromHttpContentAsync</c> throws a
    /// secondary <see cref="InvalidOperationException"/>; returning the buffering exception lets the caller rethrow
    /// the original transport failure instead. The cancellation check sits after the catch rather than in a
    /// filter on it, so it also covers the targets whose <c>LoadIntoBufferAsync</c> polyfill drops the token and
    /// therefore never throws.
    /// </remarks>
    internal static async Task<Exception?> TryBufferContentAsync(HttpContent content, CancellationToken cancellationToken)
    {
        Exception? failure = null;
        try
        {
            await content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception bufferingException)
        {
            failure = bufferingException;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return failure;
    }

    /// <summary>Buffers a response without reading more than the configured limit into memory.</summary>
    /// <param name="content">The response content.</param>
    /// <param name="maxBytes">The maximum size in bytes.</param>
    /// <param name="cancellationToken">A token to cancel buffering.</param>
    /// <returns>The stream owned by the buffered content.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is cancelled before or during buffering.</exception>
    /// <exception cref="HttpRequestException">The response exceeds <paramref name="maxBytes"/>.</exception>
    private static async Task<Stream> BufferResponseContentAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDeclaredResponseTooLarge(content, maxBytes);

#if NET9_0_OR_GREATER
        await content.LoadIntoBufferAsync(maxBytes, cancellationToken).ConfigureAwait(false);
#else
        // This overload takes no token, so a server that trickles bytes would keep the read alive after cancellation.
        // Disposing the content closes its stream and fails the pending read, which is reported as the cancellation.
        using (cancellationToken.Register(static state => ((HttpContent)state).Dispose(), content))
        {
            try
            {
                await content.LoadIntoBufferAsync(maxBytes).ConfigureAwait(false);
            }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(ex.Message, ex, cancellationToken);
            }
        }
#endif

        // HttpContent can skip the bounded copy if a handler has already buffered it.
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        if (stream.CanSeek && stream.Length > maxBytes)
        {
            throw CreateResponseBufferLimitException(maxBytes);
        }

        return stream;
    }

    /// <summary>Rejects a response whose declared length is over the limit.</summary>
    /// <param name="content">The response content.</param>
    /// <param name="maxBytes">The byte limit.</param>
    /// <exception cref="HttpRequestException">The response exceeds the limit.</exception>
    private static void ThrowIfDeclaredResponseTooLarge(HttpContent content, int? maxBytes)
    {
        if (content.Headers.ContentLength > maxBytes)
        {
            throw CreateResponseBufferLimitException(maxBytes.GetValueOrDefault());
        }
    }

    /// <summary>Creates the failure for a response larger than the configured limit.</summary>
    /// <param name="maxBytes">The byte limit.</param>
    /// <returns>The size-limit exception.</returns>
    private static HttpRequestException CreateResponseBufferLimitException(int maxBytes)
    {
        var message = $"The response content exceeds the configured limit of {maxBytes} bytes.";
#if NET9_0_OR_GREATER
        return new(HttpRequestError.ConfigurationLimitExceeded, message);
#else
        var exception = new HttpRequestException(message);
        exception.Data[ResponseLimitFailureKey] = true;
        return exception;
#endif
    }

    /// <summary>The outcome of attempting to send a request.</summary>
    /// <typeparam name="T">The result type returned to the caller.</typeparam>
    /// <param name="HasResponse">Whether the send produced a response.</param>
    /// <param name="Response">The response, or null when the send failed.</param>
    /// <param name="FailureResult">The captured failure value when the send failed.</param>
    internal readonly record struct SendResult<T>(
        bool HasResponse,
        HttpResponseMessage? Response,
        T? FailureResult)
    {
        /// <summary>Creates a successful result wrapping the given response.</summary>
        /// <param name="response">The response produced by the send.</param>
        /// <returns>A result indicating a response is present.</returns>
        internal static SendResult<T> FromResponse(HttpResponseMessage response) =>
            new(true, response, default);

        /// <summary>Creates a failed result wrapping the captured failure value.</summary>
        /// <param name="failureResult">The captured failure result.</param>
        /// <returns>A result indicating the send failed.</returns>
        internal static SendResult<T> FromFailure(T? failureResult) =>
            new(false, null, failureResult);
    }
}
