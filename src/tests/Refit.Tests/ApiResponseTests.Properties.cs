// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks response state and guards across the full HTTP status range.</summary>
public sealed partial class ApiResponseTests
{
    /// <summary>Verifies status success, semantic success and payload availability are separate states.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task EnsureSuccessfulAsync_StatusAndCapturedError_MatchResponseState() =>
        Gen.Select(Gen.Int[100, 599], Gen.Bool, Gen.Bool).SampleAsync(static async (code, captureError, hasContent) =>
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ExampleUri);
            using var message = new HttpResponseMessage((HttpStatusCode)code) { RequestMessage = request };
            var settings = new RefitSettings();
            var error = captureError ? await ApiException.Create("Captured error", request, request.Method, message, settings) : null;
            using var response = new ApiResponse<string>(message, hasContent ? PayloadContent : null, settings, error);
            var successCode = code is >= (int)HttpStatusCode.OK and < (int)HttpStatusCode.MultipleChoices;
            var success = successCode && !captureError;

            await Assert.That(response.IsReceived).IsTrue();
            await Assert.That(response.IsSuccessStatusCode).IsEqualTo(successCode);
            await Assert.That(response.IsSuccessful).IsEqualTo(success);
            await Assert.That(response.IsSuccessfulWithContent).IsEqualTo(success && hasContent);
            await Assert.That(response.HasResponseError(out var typedError)).IsEqualTo(captureError);
            await Assert.That(typedError).IsSameReferenceAs(error);
            if (success)
            {
                await Assert.That(await response.EnsureSuccessfulAsync()).IsSameReferenceAs(response);
            }
            else
            {
                var thrown = await Assert.That(async () => await response.EnsureSuccessfulAsync()).Throws<ApiException>();
                if (captureError)
                {
                    await Assert.That(thrown).IsSameReferenceAs(error);
                }
            }
        });

    /// <summary>Verifies a transport failure has no response metadata and the interface guard rethrows the error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task MissingResponse_RequestError_LeavesHttpMetadataUnset() =>
        Gen.OneOf(HttpMethod.Get, HttpMethod.Put, HttpMethod.Post, HttpMethod.Delete).SampleAsync(static async method =>
        {
            using var request = new HttpRequestMessage(method, ExampleUri);
            var settings = new RefitSettings();
            var error = new ApiRequestException("transport failure", request, method, settings);
            using var response = new ApiResponse<string>(request, null, null, settings, error);
            IApiResponse contract = response;

            await Assert.That(response.IsReceived).IsFalse();
            await Assert.That(response.StatusCode).IsNull();
            await Assert.That(response.Headers).IsNull();
            await Assert.That(response.Version).IsNull();
            await Assert.That(response.HasRequestError(out var typed)).IsTrue();
            await Assert.That(typed).IsSameReferenceAs(error);
            var thrown = await Assert.That(async () => await contract.EnsureSuccessfulAsync()).Throws<ApiRequestException>();
            await Assert.That(thrown).IsSameReferenceAs(error);
        });
}
