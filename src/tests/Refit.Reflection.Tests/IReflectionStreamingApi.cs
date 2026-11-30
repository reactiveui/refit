// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Reflection.Tests;

/// <summary>Fixture exercising <see cref="IAsyncEnumerable{T}"/> streaming responses through the reflection builder.</summary>
public interface IReflectionStreamingApi
{
    /// <summary>Streams the elements of a JSON array response.</summary>
    /// <param name="group">The route segment value.</param>
    /// <returns>The streamed items.</returns>
    [Get("/groups/{group}/array")]
    IAsyncEnumerable<ReflectionStreamItem> GetArray(string group);

    /// <summary>Streams a JSON array response, observing the supplied cancellation token.</summary>
    /// <param name="group">The route segment value.</param>
    /// <param name="cancellationToken">A token to cancel streaming.</param>
    /// <returns>The streamed items.</returns>
    [Get("/groups/{group}/array")]
    IAsyncEnumerable<ReflectionStreamItem> GetArrayCancellable(string group, CancellationToken cancellationToken);
}
