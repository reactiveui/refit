// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if NET8_0_OR_GREATER
using System.Text.Json.Serialization.Metadata;

namespace Refit;

/// <summary>Reads the System.Text.Json metadata a caller attached to a request.</summary>
internal static class RequestJsonTypeInfo
{
    /// <summary>The request option key that carries the explicit JSON metadata.</summary>
    internal const string OptionKey = "Refit.JsonTypeInfo";

    /// <summary>Gets the explicit JSON metadata the caller attached to a request.</summary>
    /// <typeparam name="T">The type of the response body.</typeparam>
    /// <param name="request">The request message.</param>
    /// <returns>The metadata, or <see langword="null"/> when the caller supplied none for <typeparamref name="T"/>.</returns>
    internal static JsonTypeInfo<T>? Get<T>(HttpRequestMessage request) =>
        request.Options.TryGetValue(new HttpRequestOptionsKey<JsonTypeInfo>(OptionKey), out var typeInfo)
            ? typeInfo as JsonTypeInfo<T>
            : null;
}
#endif
