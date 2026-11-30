// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Tasks;

namespace Refit.Tests;

/// <summary>A Refit API posting a form body the generator flattens at compile time.</summary>
public interface IGeneratedNestedFormApi
{
    /// <summary>Posts a nested URL-encoded form body.</summary>
    /// <param name="body">The form payload.</param>
    /// <returns>The response string.</returns>
    [Post("/form")]
    Task<string> Post([Body(BodySerializationMethod.UrlEncoded)] NestedFormBody body);

    /// <summary>Posts a form body whose nested values may hold derived instances.</summary>
    /// <param name="body">The form payload.</param>
    /// <returns>The response string.</returns>
    [Post("/poly")]
    Task<string> PostPolymorphic([Body(BodySerializationMethod.UrlEncoded)] PolymorphicFormBody body);

    /// <summary>Calls a route whose placeholder reaches an enum through two properties.</summary>
    /// <param name="route">The route object.</param>
    /// <returns>A task representing the request.</returns>
    [Get("/modes/{route.Home.Mode}")]
    Task Route(NestedFormRoute route);
}
