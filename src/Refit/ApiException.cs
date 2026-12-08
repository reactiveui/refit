// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;

namespace Refit;

/// <summary>Represents an error that occurred after a response was received from the server.</summary>
[System.Diagnostics.DebuggerDisplay("{StatusCode}")]
[SuppressMessage(
    "Design",
    "SST1488:Exception types should declare the standard constructors",
    Justification = "This exception requires HTTP request/response context and cannot be constructed via the parameterless or message-only constructors.")]
[SuppressMessage("Design", "CA1032", Justification = "The shipped exception contract requires request, response and serializer context; standard constructors would fabricate that context.")]
public class ApiException : ApiExceptionBase
{
    /// <summary>Initializes a new instance of the <see cref="ApiException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="httpMethod">The HTTP method.</param>
    /// <param name="content">The content.</param>
    /// <param name="statusCode">The status code.</param>
    /// <param name="reasonPhrase">The reason phrase.</param>
    /// <param name="headers">The headers.</param>
    /// <param name="refitSettings">The refit settings.</param>
    protected ApiException(
        HttpRequestMessage message,
        HttpMethod httpMethod,
        string? content,
        HttpStatusCode statusCode,
        string? reasonPhrase,
        HttpResponseHeaders headers,
        RefitSettings refitSettings)
        : this(
            message,
            httpMethod,
            content,
            statusCode,
            reasonPhrase,
            headers,
            refitSettings,
            null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ApiException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="httpMethod">The HTTP method.</param>
    /// <param name="content">The content.</param>
    /// <param name="statusCode">The status code.</param>
    /// <param name="reasonPhrase">The reason phrase.</param>
    /// <param name="headers">The headers.</param>
    /// <param name="refitSettings">The refit settings.</param>
    /// <param name="innerException">The inner exception.</param>
    [SuppressMessage("Design", "SST1472:Signatures should not declare too many parameters", Justification = "Shipped protected API constructor; grouping parameters would break the public surface.")]
    protected ApiException(
        HttpRequestMessage message,
        HttpMethod httpMethod,
        string? content,
        HttpStatusCode statusCode,
        string? reasonPhrase,
        HttpResponseHeaders headers,
        RefitSettings refitSettings,
        Exception? innerException)
        : this(
            CreateMessage(statusCode, reasonPhrase),
            message,
            httpMethod,
            content,
            statusCode,
            reasonPhrase,
            headers,
            refitSettings,
            innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ApiException"/> class.</summary>
    /// <param name="exceptionMessage">The exception message.</param>
    /// <param name="message">The message.</param>
    /// <param name="httpMethod">The HTTP method.</param>
    /// <param name="content">The content.</param>
    /// <param name="statusCode">The status code.</param>
    /// <param name="reasonPhrase">The reason phrase.</param>
    /// <param name="headers">The headers.</param>
    /// <param name="refitSettings">The refit settings.</param>
    [SuppressMessage("Design", "SST1472:Signatures should not declare too many parameters", Justification = "Shipped protected API constructor; grouping parameters would break the public surface.")]
    protected ApiException(
        string exceptionMessage,
        HttpRequestMessage message,
        HttpMethod httpMethod,
        string? content,
        HttpStatusCode statusCode,
        string? reasonPhrase,
        HttpResponseHeaders headers,
        RefitSettings refitSettings)
        : this(
            exceptionMessage,
            message,
            httpMethod,
            content,
            statusCode,
            reasonPhrase,
            headers,
            refitSettings,
            null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ApiException"/> class.</summary>
    /// <param name="exceptionMessage">The exception message.</param>
    /// <param name="message">The message.</param>
    /// <param name="httpMethod">The HTTP method.</param>
    /// <param name="content">The content.</param>
    /// <param name="statusCode">The status code.</param>
    /// <param name="reasonPhrase">The reason phrase.</param>
    /// <param name="headers">The headers.</param>
    /// <param name="refitSettings">The refit settings.</param>
    /// <param name="innerException">The inner exception.</param>
    [SuppressMessage("Design", "SST1472:Signatures should not declare too many parameters", Justification = "Shipped protected API constructor; grouping parameters would break the public surface.")]
    protected ApiException(
        string exceptionMessage,
        HttpRequestMessage message,
        HttpMethod httpMethod,
        string? content,
        HttpStatusCode statusCode,
        string? reasonPhrase,
        HttpResponseHeaders headers,
        RefitSettings refitSettings,
        Exception? innerException)
        : base(exceptionMessage, message, httpMethod, refitSettings, innerException)
    {
        StatusCode = statusCode;
        ReasonPhrase = reasonPhrase;
        Headers = headers;
        Content = content;
    }

    /// <summary>Gets the HTTP response status code.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Gets the reason phrase which typically is sent by the server together with the status code.</summary>
    public string? ReasonPhrase { get; }

    /// <summary>Gets the HTTP response headers.</summary>
    /// <remarks>
    /// These are the raw, unredacted response headers and may contain sensitive values such as <c>Set-Cookie</c>.
    /// Anything that serializes this exception (structured logging, telemetry) will capture them; scrub with
    /// <see cref="RefitSettings.ExceptionRedactor"/> if that is a concern.
    /// </remarks>
    public HttpResponseHeaders Headers { get; }

    /// <summary>Gets the HTTP response content headers as defined in RFC 2616.</summary>
    public HttpContentHeaders? ContentHeaders { get; protected set; }

    /// <summary>Gets or sets the HTTP response content as a string.</summary>
    /// <remarks>
    /// This is the raw, unredacted response body. The setter exists so that
    /// <see cref="RefitSettings.ExceptionRedactor"/> can scrub it before the exception propagates. Setting it also
    /// clears the problem details a <see cref="ValidationApiException"/> parsed from the old body.
    /// </remarks>
    public string? Content
    {
        get;
        set
        {
            field = value;
            ParsedProblemDetails = null;
        }
    }

    /// <summary>Gets a value indicating whether the response has content.</summary>
    [MemberNotNullWhen(true, nameof(Content))]
    public bool HasContent => !string.IsNullOrWhiteSpace(Content);

    /// <summary>Gets or sets the problem details parsed from <see cref="Content"/>, which a change to the body clears.</summary>
    internal ProblemDetails? ParsedProblemDetails { get; set; }

    /// <summary>Create an instance of <see cref="ApiException"/>.</summary>
    /// <param name="message">The HTTP Request message used to send the request.</param>
    /// <param name="httpMethod">The HTTP method used to send the request.</param>
    /// <param name="response">The HTTP Response message.</param>
    /// <param name="refitSettings">Refit settings used to sent the request.</param>
    /// <returns>A newly created <see cref="ApiException"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<ApiException> Create(
        HttpRequestMessage message,
        HttpMethod httpMethod,
        HttpResponseMessage response,
        RefitSettings refitSettings) =>
        Create(message, httpMethod, response, refitSettings, null);

    /// <summary>Create an instance of <see cref="ApiException"/>.</summary>
    /// <param name="message">The HTTP Request message used to send the request.</param>
    /// <param name="httpMethod">The HTTP method used to send the request.</param>
    /// <param name="response">The HTTP Response message.</param>
    /// <param name="refitSettings">Refit settings used to sent the request.</param>
    /// <param name="innerException">Add an inner exception to the <see cref="ApiException"/>.</param>
    /// <returns>A newly created <see cref="ApiException"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="response"/> carries a success status code, so there is no failure to represent.</exception>
    public static Task<ApiException> Create(
        HttpRequestMessage message,
        HttpMethod httpMethod,
        HttpResponseMessage response,
        RefitSettings refitSettings,
        Exception? innerException)
    {
        ArgumentExceptionHelper.ThrowIfNull(response);

        if (response.IsSuccessStatusCode)
        {
            throw new ArgumentException("Response is successful, cannot create an ApiException.", nameof(response));
        }

        var exceptionMessage = CreateMessage(response.StatusCode, response.ReasonPhrase);
        return Create(
            exceptionMessage,
            message,
            httpMethod,
            response,
            refitSettings,
            innerException);
    }

    /// <summary>Create an instance of <see cref="ApiException"/> with a custom exception message.</summary>
    /// <param name="exceptionMessage">A custom exception message.</param>
    /// <param name="message">The HTTP Request message used to send the request.</param>
    /// <param name="httpMethod">The HTTP method used to send the request.</param>
    /// <param name="response">The HTTP Response message.</param>
    /// <param name="refitSettings">Refit settings used to send the request.</param>
    /// <returns>A newly created <see cref="ApiException"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<ApiException> Create(
        string exceptionMessage,
        HttpRequestMessage message,
        HttpMethod httpMethod,
        HttpResponseMessage response,
        RefitSettings refitSettings) =>
        Create(exceptionMessage, message, httpMethod, response, refitSettings, null);

    /// <summary>Create an instance of <see cref="ApiException"/> with a custom exception message.</summary>
    /// <param name="exceptionMessage">A custom exception message.</param>
    /// <param name="message">The HTTP Request message used to send the request.</param>
    /// <param name="httpMethod">The HTTP method used to send the request.</param>
    /// <param name="response">The HTTP Response message.</param>
    /// <param name="refitSettings">Refit settings used to send the request.</param>
    /// <param name="innerException">Add an inner exception to the <see cref="ApiException"/>.</param>
    /// <returns>A newly created <see cref="ApiException"/>.</returns>
    public static Task<ApiException> Create(
        string exceptionMessage,
        HttpRequestMessage message,
        HttpMethod httpMethod,
        HttpResponseMessage response,
        RefitSettings refitSettings,
        Exception? innerException)
    {
        ArgumentExceptionHelper.ThrowIfNull(response);
        return CreateWithContentAsync(exceptionMessage, message, httpMethod, response, refitSettings, innerException, CancellationToken.None);
    }

    /// <summary>Creates an exception and captures the response content.</summary>
    /// <param name="exceptionMessage">The exception message.</param>
    /// <param name="message">The HTTP request.</param>
    /// <param name="httpMethod">The HTTP method.</param>
    /// <param name="response">The HTTP response.</param>
    /// <param name="refitSettings">The settings for error capture.</param>
    /// <param name="innerException">The underlying error, if any.</param>
    /// <param name="cancellationToken">A token to cancel reading the response.</param>
    /// <returns>The API exception.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="response"/> is null.</exception>
    public static async Task<ApiException> CreateWithContentAsync(
        string exceptionMessage,
        HttpRequestMessage message,
        HttpMethod httpMethod,
        HttpResponseMessage response,
        RefitSettings refitSettings,
        Exception? innerException,
        CancellationToken cancellationToken)
    {
        ArgumentExceptionHelper.ThrowIfNull(response);
        var exception = new ApiException(
            exceptionMessage,
            message,
            httpMethod,
            null,
            response.StatusCode,
            response.ReasonPhrase,
            response.Headers,
            refitSettings,
            innerException)
        { RequestContent = GetCapturedRequestContent(message), };

        if (response.Content is not null)
        {
            try
            {
                RequestExecutionHelpers.MaterializeContentLength(response.Content);
                exception.ContentHeaders = response.Content.Headers;
                if (!RequestExecutionHelpers.IsResponseBufferLimitFailure(response.Content, refitSettings, innerException))
                {
                    exception.Content = await ReadContentCappedAsync(
                            response.Content,
                            refitSettings.MaxExceptionContentLength,
                            cancellationToken,
                            rewind: innerException is not null && response.IsSuccessStatusCode)
                        .ConfigureAwait(false);
                }

                // Content.Headers is never null on a real HttpContent, so only the ContentType/MediaType
                // null cases are meaningful here and both are exercised by the tests.
                var mediaType = response.Content.Headers.ContentType?.MediaType;
                if (mediaType?.Equals("application/problem+json", StringComparison.OrdinalIgnoreCase) ?? false)
                {
                    exception = ValidationApiException.Create(exception);
                }

                response.Content.Dispose();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception readException)
            {
                _ = readException;

                // NB: We're already handling an exception at this point,
                // so we want to make sure we don't throw another one
                // that hides the real error.
            }
        }

        refitSettings.ExceptionRedactor?.Invoke(exception);
        return exception;
    }

    /// <summary>Get the deserialized response content as nullable <typeparamref name="T"/>.</summary>
    /// <typeparam name="T">Type to deserialize the content to.</typeparam>
    /// <returns>The response content deserialized as <typeparamref name="T"/></returns>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by callers.")]
    public async Task<T?> GetContentAsAsync<T>() =>
        HasContent
            ? await RefitSettings
                .ContentSerializer.FromHttpContentAsync<T>(new StringContent(Content))
                .ConfigureAwait(false)
            : default;

    /// <summary>
    /// Synchronously deserializes the buffered response content as <typeparamref name="T"/>. The content is already
    /// a string, so this can run inside an exception filter where awaiting is not allowed by the CLR.
    /// </summary>
    /// <typeparam name="T">Type to deserialize the content to.</typeparam>
    /// <returns>The deserialized content, or <see langword="default"/> when there is no content.</returns>
    /// <exception cref="NotSupportedException">
    /// Thrown when the configured <see cref="IHttpContentSerializer"/> does not implement
    /// <see cref="ISynchronousContentDeserializer"/>.
    /// </exception>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by callers.")]
    public T? GetContentAs<T>()
    {
        if (!HasContent)
        {
            return default;
        }

        if (RefitSettings.ContentSerializer is not ISynchronousContentDeserializer synchronousDeserializer)
        {
            throw new NotSupportedException(
                $"The configured content serializer '{RefitSettings.ContentSerializer.GetType()}' does not "
                + $"implement {nameof(ISynchronousContentDeserializer)}; use {nameof(GetContentAsAsync)} instead.");
        }

        return synchronousDeserializer.DeserializeFromString<T>(Content);
    }

    /// <summary>
    /// Attempts to synchronously deserialize the buffered response content as <typeparamref name="T"/> without
    /// throwing, making it usable from an exception filter:
    /// <c>catch (ApiException ex) when (ex.TryGetContentAs&lt;Error&gt;(out var error))</c>.
    /// </summary>
    /// <typeparam name="T">Type to deserialize the content to.</typeparam>
    /// <param name="content">The deserialized content when this returns <see langword="true"/>; otherwise <see langword="default"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the content was present and deserialized to a non-null value; otherwise <see langword="false"/>.
    /// </returns>
    [SuppressMessage(
        "Design",
        "SST2307:Generic method type parameters should be inferable from the parameters",
        Justification = "Type parameter intentionally specified explicitly by callers.")]
    public bool TryGetContentAs<T>(out T? content)
    {
        content = default;
        if (!HasContent || RefitSettings.ContentSerializer is not ISynchronousContentDeserializer synchronousDeserializer)
        {
            return false;
        }

        try
        {
            content = synchronousDeserializer.DeserializeFromString<T>(Content);
        }
        catch (Exception)
        {
            content = default;
            return false;
        }

        return content is not null;
    }

    /// <summary>Reads the response body as a string, bounding the number of characters when a limit is configured.</summary>
    /// <param name="content">The response content to read.</param>
    /// <param name="maxChars">The maximum number of characters to read, or <see langword="null"/> for unbounded.</param>
    /// <param name="cancellationToken">A token to cancel reading the response.</param>
    /// <param name="rewind">Whether a deserializer may have already read the buffered body.</param>
    /// <returns>The (possibly truncated) response body.</returns>
    internal static async Task<string> ReadContentCappedAsync(
        HttpContent content,
        int? maxChars,
        CancellationToken cancellationToken,
        bool rewind = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
#if NET6_0_OR_GREATER
        if (maxChars is null)
        {
            return await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
#endif

        if (maxChars <= 0)
        {
            return string.Empty;
        }

        var charset = content.Headers.ContentType?.CharSet;
        var encoding = charset is not null && !string.IsNullOrWhiteSpace(charset)
            ? Encoding.GetEncoding(charset.Trim('"'))
            : Encoding.UTF8;
        var stream = await GetErrorContentStreamAsync(content, encoding, maxChars, rewind, cancellationToken).ConfigureAwait(false);
#if NET6_0_OR_GREATER
        await using var streamScope = stream.ConfigureAwait(false);
        using var reader = new StreamReader(stream, encoding, leaveOpen: true);
#else
        using var streamScope = stream;
        using var reader = new StreamReader(new CancellationReadStream(stream, cancellationToken), encoding);
        if (maxChars is null)
        {
            return await reader.ReadToEndAsync().ConfigureAwait(false);
        }
#endif
        const int readSize = 1024;
        var limit = maxChars.Value;
        var buffer = new char[Math.Min(limit, readSize)];
        var body = new StringBuilder(buffer.Length);
        while (body.Length < limit)
        {
            var count = Math.Min(buffer.Length, limit - body.Length);
#if NET6_0_OR_GREATER
            var read = await reader
                .ReadAsync(buffer.AsMemory(0, count), cancellationToken)
                .ConfigureAwait(false);
#else
            var read = await reader.ReadAsync(buffer, 0, count).ConfigureAwait(false);
#endif
            if (read == 0)
            {
                break;
            }

            _ = body.Append(buffer, 0, read);
        }

        return body.ToString();
    }

    /// <summary>Builds the exception message from the status code and reason phrase.</summary>
    /// <param name="statusCode">The HTTP status code.</param>
    /// <param name="reasonPhrase">The reason phrase.</param>
    /// <returns>The formatted exception message.</returns>
    internal static string CreateMessage(HttpStatusCode statusCode, string? reasonPhrase) =>
        $"Response status code does not indicate success: {(int)statusCode} ({reasonPhrase}).";

    /// <summary>Reads the request body string captured before sending, if request-content capture was enabled.</summary>
    /// <param name="request">The request message that carries the captured content option.</param>
    /// <returns>The captured request content, or <see langword="null"/> when none was captured.</returns>
#if NET6_0_OR_GREATER
    internal static string? GetCapturedRequestContent(HttpRequestMessage request) =>
        request.Options.TryGetValue(
            new HttpRequestOptionsKey<string>(HttpRequestMessageOptions.RequestContent),
            out var captured)
            ? captured
            : null;
#else
    internal static string? GetCapturedRequestContent(HttpRequestMessage request) =>
        request.Properties.TryGetValue(HttpRequestMessageOptions.RequestContent, out var captured)
            ? captured as string
            : null;
#endif

    /// <summary>Opens the error stream or recovers a prefix of the buffer after a serializer disposed its stream.</summary>
    /// <param name="content">The response content.</param>
    /// <param name="encoding">The expected text encoding.</param>
    /// <param name="maxChars">The maximum number of characters to capture.</param>
    /// <param name="rewind">Whether a deserializer may have already read the buffered body.</param>
    /// <param name="cancellationToken">A token to cancel reading the response.</param>
    /// <returns>The stream to decode.</returns>
    private static async Task<Stream> GetErrorContentStreamAsync(
        HttpContent content,
        Encoding encoding,
        int? maxChars,
        bool rewind,
        CancellationToken cancellationToken)
    {
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        if (!rewind)
        {
            return stream;
        }

        if (stream.CanSeek)
        {
            stream.Position = 0;
            return stream;
        }

        if (stream.CanRead || maxChars is not { } limit)
        {
            return stream;
        }

        // HttpContent retains its buffer after the serializer disposes the cached read stream.
        // Copy only enough bytes to decode the requested prefix, even if a BOM changes the encoding.
        const int maxPreambleLength = 4;
        var bytesPerCharacter = Math.Max(maxPreambleLength, encoding.GetMaxByteCount(1));
        var maxBytes = (int)Math.Min(int.MaxValue, ((long)bytesPerCharacter * limit) + maxPreambleLength);
        var prefix = new ErrorBodyPrefixStream(maxBytes, cancellationToken);
        var copied = false;
        try
        {
#if NET6_0_OR_GREATER
            await content.CopyToAsync(prefix, cancellationToken).ConfigureAwait(false);
#else
            await content.CopyToAsync(prefix).ConfigureAwait(false);
#endif
            copied = true;
        }
        finally
        {
            // The caller owns the prefix only when the copy succeeds.
            if (!copied)
            {
#if NET6_0_OR_GREATER
                await prefix.DisposeAsync().ConfigureAwait(false);
#else
                prefix.Dispose();
#endif
            }
        }

        prefix.Position = 0;
        return prefix;
    }
}
