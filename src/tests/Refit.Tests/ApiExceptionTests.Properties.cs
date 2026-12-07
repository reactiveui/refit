// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of error-body handling in <see cref="ApiException"/>.</summary>
public sealed partial class ApiExceptionTests
{
    /// <summary>The lowest status code the failure tests use.</summary>
    private const int LowestFailureStatus = 400;

    /// <summary>The highest status code the failure tests use.</summary>
    private const int HighestFailureStatus = 599;

    /// <summary>The largest character limit the capped-read tests use.</summary>
    private const int MaxCharacterLimit = 60;

    /// <summary>The largest chunk the capped-read tests use.</summary>
    private const int MaxChunkSize = 7;

    /// <summary>Gets a generator of failure status codes.</summary>
    private static Gen<HttpStatusCode> FailureStatusGen { get; } =
        Gen.Int[LowestFailureStatus, HighestFailureStatus].Select(static status => (HttpStatusCode)status);

    /// <summary>Gets a generator of bodies that cannot be valid problem details.</summary>
    private static Gen<string> InvalidProblemBodyGen { get; } = Gen.OneOf(
        Gen.OneOf("{\"status\":\"400\"}", "{\"status\":null}", "{\"status\":1.5}", "{\"status\":99999999999}", "[1]", "\"text\"", "42", "null", "{", "   ", string.Empty),
        GeneratedProblemDetails.TextGen.Select(static text => $"x{text}"),
        Gen.Select(GeneratedProblemDetails.Generator, Gen.Double[0, 1], static (document, fraction) =>
        {
            var json = document.ToJson();
            return json[..(int)(fraction * (json.Length - 1))];
        }));

    /// <summary>Verifies a problem-details body with an int status, or none, gives a validation exception that carries the fields.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Create_ProblemDocument_ReturnsValidationExceptionWithTheFields() =>
        Gen.Select(GeneratedProblemDetails.Generator, FailureStatusGen).SampleAsync(static async (document, status) =>
        {
            var exception = await CreateAsync(status, document.ToJson());

            await Assert.That(exception).IsTypeOf<ValidationApiException>();
            var validation = (ValidationApiException)exception;
            using (Assert.Multiple())
            {
                await Assert.That(validation.Content?.Title).IsEqualTo(document.Title);
                await Assert.That(validation.Content?.Status).IsEqualTo(document.Status ?? 0);
                await Assert.That(validation.StatusCode).IsEqualTo(status);
            }
        });

    /// <summary>Verifies a body that is not problem details never makes the factory throw and falls back to a plain exception holding the body.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Create_InvalidProblemBody_ReturnsPlainExceptionWithTheBody() =>
        Gen.Select(InvalidProblemBodyGen, FailureStatusGen).SampleAsync(static async (body, status) =>
        {
            var exception = await CreateAsync(status, body);

            using (Assert.Multiple())
            {
                await Assert.That(exception).IsNotTypeOf<ValidationApiException>();
                await Assert.That(exception.Content).IsEqualTo(body);
                await Assert.That(exception.StatusCode).IsEqualTo(status);
            }
        });

    /// <summary>Verifies the capped read returns the leading characters of the body, whatever the characters and however the stream chunks them.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task ReadContentCappedAsync_AnyLimit_ReturnsTheLeadingCharacters(CancellationToken cancellationToken) =>
        Gen.Select(GeneratedProblemDetails.TextGen, Gen.Int[-1, MaxCharacterLimit], Gen.Int[1, MaxChunkSize]).SampleAsync(async (text, limit, chunk) =>
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            using StreamContent capped = new(new ChunkedStream(bytes, chunk));
            using StreamContent unbounded = new(new ChunkedStream(bytes, chunk));
            var expected = limit <= 0 ? string.Empty : text[..Math.Min(limit, text.Length)];

            using (Assert.Multiple())
            {
                await Assert.That(await ApiException.ReadContentCappedAsync(capped, limit, cancellationToken)).IsEqualTo(expected);
                await Assert.That(await ApiException.ReadContentCappedAsync(unbounded, null, cancellationToken)).IsEqualTo(text);
            }
        });

    /// <summary>Verifies the message names the numeric status code for every int value and the reason phrase.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task CreateMessage_AnyStatusCode_NamesTheNumberAndReason() =>
        Gen.Select(Gen.Int, GeneratedProblemDetails.TextGen).SampleAsync(static async (status, reason) =>
        {
            var message = ApiException.CreateMessage((HttpStatusCode)status, reason);

            await Assert.That(message).IsEqualTo($"Response status code does not indicate success: {status} ({reason}).");
        });

    /// <summary>Creates the exception for a failed response that carries a problem-details content type.</summary>
    /// <param name="status">The response status code.</param>
    /// <param name="body">The response body.</param>
    /// <returns>The exception.</returns>
    private static async Task<ApiException> CreateAsync(HttpStatusCode status, string body)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, ExampleUri);
        using HttpResponseMessage response = new(status) { Content = new StringContent(body, Encoding.UTF8, ProblemJsonMediaType) };

        return await ApiException.Create(request, HttpMethod.Get, response, new());
    }

    /// <summary>A stream that returns a few bytes at a time, as a slow network does.</summary>
    /// <param name="bytes">The bytes to serve.</param>
    /// <param name="chunk">The most bytes one read returns.</param>
    private sealed class ChunkedStream(byte[] bytes, int chunk) : MemoryStream(bytes, false)
    {
        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, chunk));

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, chunk)]);

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            base.ReadAsync(buffer, offset, Math.Min(count, chunk), cancellationToken);
    }
}
