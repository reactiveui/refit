// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit;

/// <summary>Configures exceptions for a Refit client.</summary>
[System.Diagnostics.DebuggerDisplay("RefitExceptionsSettings")]
public sealed class RefitExceptionsSettings
{
    /// <summary>The default maximum number of error body characters to capture.</summary>
    private const int DefaultMaxExceptionContentLength = 64 * 1024;

    /// <summary>The factory delegate used when the caller has not configured a custom factory.</summary>
    private readonly Func<HttpResponseMessage, ValueTask<Exception?>> _defaultExceptionFactory;

    /// <summary>The settings used to create HTTP exceptions.</summary>
    private readonly RefitSettings _settings;

    /// <summary>Initializes a new instance of the <see cref="RefitExceptionsSettings"/> class.</summary>
    /// <param name="settings">The settings used when constructing exceptions.</param>
    internal RefitExceptionsSettings(RefitSettings settings)
    {
        _settings = settings;
        _defaultExceptionFactory = new DefaultApiExceptionFactory(settings).CreateAsync;
        ExceptionFactory = _defaultExceptionFactory;
        TransportExceptionFactory = settings.DefaultTransportExceptionFactory();
    }

    /// <summary>Gets or sets a function to provide <see cref="Exception"/> based on <see cref="HttpResponseMessage"/>. If function returns null - no exception is thrown.</summary>
    public Func<HttpResponseMessage, ValueTask<Exception?>> ExceptionFactory { get; set; }

    /// <summary>
    /// Gets or sets a function to provide <see cref="Exception"/> when deserialization exception is encountered.
    /// If function returns null - no exception is thrown.
    /// </summary>
    public Func<HttpResponseMessage, Exception, ValueTask<Exception?>>? DeserializationExceptionFactory { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the request body is captured as a string before sending so it can be
    /// read from <see cref="ApiExceptionBase.RequestContent"/> when a request fails (defaults to false).
    /// </summary>
    /// <remarks>
    /// By default <see cref="HttpClient"/> disposes the request content once the request is sent, so the body cannot
    /// be read back from the exception. Enabling this buffers the body into memory before sending;
    /// avoid it for large or streamed uploads.
    /// <para>
    /// Security note: the captured body frequently contains credentials or PII (for example login, token-refresh, or
    /// payment payloads) and is exposed as a public property on the thrown exception. Use
    /// <see cref="ExceptionRedactor"/> to scrub it before the exception reaches a logging or telemetry pipeline that
    /// serializes exception objects.
    /// </para>
    /// </remarks>
    public bool CaptureRequestContent { get; set; }

    /// <summary>Gets or sets the maximum number of error body characters captured in <see cref="ApiException.Content"/>. Defaults to 65,536.</summary>
    /// <remarks>
    /// Error responses are read with <see cref="HttpCompletionOption.ResponseHeadersRead"/>, so
    /// <see cref="HttpClient.MaxResponseContentBufferSize"/> does not apply. Set to <see langword="null"/> to capture the full body.
    /// </remarks>
    public int? MaxExceptionContentLength { get; set; } = DefaultMaxExceptionContentLength;

    /// <summary>
    /// Gets or sets a hook invoked just before an <see cref="ApiExceptionBase"/> is returned, allowing sensitive data
    /// to be scrubbed before the exception propagates (defaults to <see langword="null"/>).
    /// </summary>
    /// <remarks>
    /// The built-in HTTP response and transport exception factories invoke this hook.
    /// A custom factory controls its own redaction.
    /// <para>
    /// An <see cref="ApiException"/> retains the live request (including the <c>Authorization</c> header and any secret
    /// <c>[Header]</c> values), the optionally captured request body, and the raw response headers (including
    /// <c>Set-Cookie</c>) and body. Logging and telemetry libraries that serialize exceptions by walking properties
    /// will capture all of it. Use this hook to remove or mask those values, for example:
    /// <code>
    /// settings.ExceptionRedactor = ex =>
    /// {
    ///     ex.RequestMessage.Headers.Authorization = null;
    ///     if (ex is ApiException api) api.Content = null;
    /// };
    /// </code>
    /// </para>
    /// </remarks>
    public Action<ApiExceptionBase>? ExceptionRedactor { get; set; }

    /// <summary>
    /// Gets or sets a factory invoked when <see cref="HttpClient.SendAsync(HttpRequestMessage)"/> throws a
    /// transport-level exception, giving callers full control over the exception that is ultimately surfaced.
    /// </summary>
    /// <remarks>
    /// The factory receives the <see cref="HttpRequestMessage"/>, the raw transport exception, and the
    /// <see cref="CancellationToken"/> that was passed to the call, and returns the exception to surface.
    /// <para>
    /// By default, an <see cref="OperationCanceledException"/> is returned unchanged when
    /// <see cref="CancellationToken.IsCancellationRequested"/> is <see langword="true"/> (so a cancelled
    /// <see cref="ApiResponse{T}"/> call throws instead of populating <c>Error</c>); every other exception
    /// is wrapped in an <see cref="ApiRequestException"/> that carries the full request context.
    /// </para>
    /// </remarks>
    public Func<HttpRequestMessage, Exception, CancellationToken, Exception> TransportExceptionFactory { get; set; }

    /// <summary>Creates an exception, passing cancellation to the default factory.</summary>
    /// <param name="response">The response to inspect.</param>
    /// <param name="cancellationToken">A token to cancel reading the response.</param>
    /// <returns>The exception, or null if none applies.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="response"/> is null.</exception>
    public ValueTask<Exception?> CreateExceptionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ArgumentExceptionHelper.ThrowIfNull(response);
        var factory = ExceptionFactory;
        if (factory != _defaultExceptionFactory)
        {
            return factory(response);
        }

        return response.IsSuccessStatusCode
            ? default
            : DefaultApiExceptionFactory.CreateExceptionAsync(response, _settings, cancellationToken);
    }
}
