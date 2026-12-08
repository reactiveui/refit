// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Compares request retries and replay with a bounded script of server responses.</summary>
public partial class HttpRetryHandlerTests
{
    /// <summary>The model's status codes eligible for retry.</summary>
    private static readonly HttpStatusCode?[] RetriedStatuses =
    [
        null, HttpStatusCode.RequestTimeout, HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError,
        HttpStatusCode.BadGateway, HttpStatusCode.ServiceUnavailable, HttpStatusCode.GatewayTimeout,
    ];

    /// <summary>Verifies attempt counts, virtual backoff intervals and replayed bytes for a script of responses.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(30_000)]
    public Task SendAsync_ScriptedResponses_MatchRetryModel(CancellationToken cancellationToken) =>
        Gen.Select(
                Gen.Select(Gen.OneOf([.. RetriedStatuses, HttpStatusCode.OK, HttpStatusCode.NotFound]), Gen.Int[-1, 5]).Array[5],
                Gen.Int[0, 4],
                Gen.Bool,
                Gen.Bool,
                Gen.Byte.Array[0, 32])
            .SampleAsync((script, maxRetries, safe, allowUnsafe, payload) =>
                AssertRetryScriptAsync(script, maxRetries, safe, allowUnsafe, payload, cancellationToken));

    /// <summary>Verifies invalid retry limits are rejected while valid combinations are accepted.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Constructor_RetryOptions_MatchValidityModel() =>
        Gen.Select(
                Gen.Int[-1, 4],
                Gen.Int[-1, 10],
                Gen.OneOf(Gen.Long[-1, 11], Gen.Long[uint.MaxValue - 1L, uint.MaxValue + 1L]),
                Gen.Int[-1, 3],
                Gen.OneOf(-1, 0, 1, double.NaN, double.PositiveInfinity),
                Gen.Int[-1, 4])
            .SampleAsync(static async (retries, baseMs, maxMs, mode, ratio, buffer) =>
            {
                var options = new HttpRetryOptions
                {
                    MaxRetries = retries,
                    BaseDelay = TimeSpan.FromMilliseconds(baseMs),
                    MaxDelay = TimeSpan.FromMilliseconds(maxMs),
                    JitterMode = (RetryJitterMode)mode,
                    JitterRatio = ratio,
                    ServerDelayJitterRatio = ratio,
                    MaxRequestContentBufferSize = buffer,
                };

                using var stub = new StubHttp();
                var build = () =>
                {
                    using var handler = stub.CreateRetryHandler(options);
                };
                var valid = retries >= 0 && baseMs >= 0 && baseMs <= maxMs && maxMs < uint.MaxValue
                    && Enum.IsDefined(options.JitterMode) && ratio >= 0 && ratio <= 1 && buffer > 0;

                if (valid)
                {
                    await Assert.That(build).ThrowsNothing();
                }
                else
                {
                    await Assert.That(build).Throws<ArgumentOutOfRangeException>();
                }
            });

    /// <summary>Runs one script and compares the observed schedule and requests with the model.</summary>
    /// <param name="script">The status and optional retry hint for each attempt. Null means a transport failure.</param>
    /// <param name="maxRetries">The configured retry ceiling.</param>
    /// <param name="safe">Whether the request method is safe to replay by default.</param>
    /// <param name="allowUnsafe">Whether unsafe methods are allowed to retry.</param>
    /// <param name="payload">The bytes to send on each attempt.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertRetryScriptAsync(
        (HttpStatusCode? Status, int HintSeconds)[] script,
        int maxRetries,
        bool safe,
        bool allowUnsafe,
        byte[] payload,
        CancellationToken cancellationToken)
    {
        const int maxDelaySeconds = 3;
        var clock = new ObservedRetryTimeProvider();
        var method = safe ? HttpMethod.Get : HttpMethod.Post;
        using var stub = new StubHttp { RequestCapture = RequestCapture.None };
        List<(byte[] Body, string? Header)> attempts = [];
        foreach (var (status, hint) in script)
        {
            stub.Add(new RouteMatcher { Method = method, Template = Endpoint }, ScriptedReply(status, hint, attempts));
        }

        var options = new HttpRetryOptions
        {
            BaseDelay = TimeSpan.FromSeconds(1),
            MaxDelay = TimeSpan.FromSeconds(maxDelaySeconds),
            MaxRetries = maxRetries,
            TimeProvider = clock,
            UseJitter = false,
            RetryUnsafeMethods = allowUnsafe,
            RetryHttpRequestExceptions = true,
        };
        using var client = HttpClientTestFactory.Create(stub.CreateRetryHandler(options));
        using var original = new HttpRequestMessage(method, Endpoint) { Content = new ByteArrayContent(payload) };
        const string mediaType = "application/octet-stream";
        original.Content.Headers.ContentType = new(mediaType);
        var delays = script.Take(safe || allowUnsafe ? maxRetries : 0)
            .Select(static (step, index) => GetScriptedDelay(step, index, maxDelaySeconds)).TakeWhile(static delay => delay.HasValue).ToArray();
        await DriveRetryClockAsync(client, original, clock, delays, script[delays.Length].Status, cancellationToken);

        await Assert.That(attempts.Count).IsEqualTo(delays.Length + 1);
        foreach (var (body, header) in attempts)
        {
            await Assert.That(body.SequenceEqual(payload)).IsTrue();
            await Assert.That(header).IsEqualTo(mediaType);
        }
    }

    /// <summary>Advances only the timers the model predicts and checks the terminal outcome.</summary>
    /// <param name="client">The client under test.</param>
    /// <param name="request">The request to retry.</param>
    /// <param name="clock">The clock reporting retry timers.</param>
    /// <param name="delays">The model's retry delays.</param>
    /// <param name="status">The response status, or null for a transport failure.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task DriveRetryClockAsync(
        HttpClient client,
        HttpRequestMessage request,
        ObservedRetryTimeProvider clock,
        TimeSpan?[] delays,
        HttpStatusCode? status,
        CancellationToken cancellationToken)
    {
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var send = client.SendAsync(request, operation.Token);
        try
        {
            foreach (var delay in delays)
            {
                if (delay > TimeSpan.Zero)
                {
                    await Assert.That(await clock.AdvanceNextAsync(operation.Token)).IsEqualTo(delay.GetValueOrDefault());
                }
            }

            if (status is { } expectedStatus)
            {
                var response = await send;
                await Assert.That(response.StatusCode).IsEqualTo(expectedStatus);
            }
            else
            {
                await Assert.That(() => send).Throws<HttpRequestException>();
            }
        }
        finally
        {
            await operation.CancelAsync();
            await ((Task)send).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (send.IsCompletedSuccessfully)
            {
                (await send).Dispose();
            }
        }
    }

    /// <summary>Creates a response that records the bytes and content type before completing an attempt.</summary>
    /// <param name="status">The status, or null for a transport failure.</param>
    /// <param name="hint">The delay in seconds, or a negative value to omit the header.</param>
    /// <param name="attempts">The recorded bodies and media types.</param>
    /// <returns>The response factory.</returns>
    private static StubResponse ScriptedReply(HttpStatusCode? status, int hint, List<(byte[] Body, string? Header)> attempts) =>
        Reply.From(async (request, token) =>
        {
            var content = await Assert.That(request.Content).IsNotNull();
            var body = await content.ReadAsByteArrayAsync(token);
            var content2 = await Assert.That(request.Content).IsNotNull();
            attempts.Add((body, content2.Headers.ContentType?.MediaType));
            if (status is null)
            {
                throw new HttpRequestException("Scripted transport failure");
            }

            var response = new HttpResponseMessage(status.Value);
            if (hint >= 0)
            {
                response.Headers.RetryAfter = new(TimeSpan.FromSeconds(hint));
            }

            return response;
        });

    /// <summary>Computes the model's next retry delay, or null when it should stop.</summary>
    /// <param name="step">The result of this attempt.</param>
    /// <param name="attempt">The zero-based attempt number.</param>
    /// <param name="maxSeconds">The largest permitted delay in seconds.</param>
    /// <returns>The delay for the next attempt, or null if ineligible.</returns>
    private static TimeSpan? GetScriptedDelay((HttpStatusCode? Status, int HintSeconds) step, int attempt, int maxSeconds) =>
        !RetriedStatuses.Contains(step.Status) || (step.Status.HasValue && step.HintSeconds > maxSeconds)
            ? null
            : TimeSpan.FromSeconds(step.Status.HasValue && step.HintSeconds >= 0 ? step.HintSeconds : Math.Min(maxSeconds, 1 << attempt));
}
