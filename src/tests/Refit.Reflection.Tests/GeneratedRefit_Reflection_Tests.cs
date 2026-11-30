// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Refit.Reflection.Tests;

namespace Refit.Implementation;

/// <summary>Adds a hand-written implementation to the container the source generator emits for this assembly.</summary>
internal static partial class GeneratedRefit_Reflection_Tests
{
    /// <summary>Carries the generated name of <see cref="IBuilderlessGeneratedApi"/> with a constructor that takes only a client.</summary>
    /// <param name="client">The HTTP client.</param>
    private sealed class RefitReflectionTestsIBuilderlessGeneratedApi(HttpClient client) : IBuilderlessGeneratedApi
    {
        /// <inheritdoc/>
        public HttpClient Client { get; } = client;
    }
}
