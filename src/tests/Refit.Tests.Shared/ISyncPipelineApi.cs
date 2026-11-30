// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Interface used to exercise the full synchronous Refit pipeline across return types.</summary>
public interface ISyncPipelineApi
{
    /// <summary>Gets the resource as a string synchronously.</summary>
    /// <returns>The resource content.</returns>
    [Get("/resource")]
    internal string GetString();

    /// <summary>Gets the resource as an <see cref="HttpResponseMessage"/> synchronously.</summary>
    /// <returns>The raw response message.</returns>
    [Get("/resource")]
    internal HttpResponseMessage GetHttpResponseMessage();

    /// <summary>Gets the resource as <see cref="HttpContent"/> synchronously.</summary>
    /// <returns>The response content.</returns>
    [Get("/resource")]
    internal HttpContent GetHttpContent();

    /// <summary>Gets the resource as a <see cref="Stream"/> synchronously.</summary>
    /// <returns>The response stream.</returns>
    [Get("/resource")]
    internal Stream GetStream();

    /// <summary>Gets the resource as an <see cref="IApiResponse{T}"/> synchronously.</summary>
    /// <returns>The typed API response.</returns>
    [Get("/resource")]
    internal IApiResponse<string> GetApiResponse();

    /// <summary>Gets the resource as a raw <see cref="IApiResponse"/> synchronously.</summary>
    /// <returns>The raw API response.</returns>
    [Get("/resource")]
    internal IApiResponse GetRawApiResponse();

    /// <summary>Invokes the resource endpoint synchronously without returning a value.</summary>
    [Get("/resource")]
    internal void DoVoid();
}
