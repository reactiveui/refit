// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Reflection.Tests;

/// <summary>
/// An interface with no Refit methods, so the source generator emits nothing for it. A hand-written type carries its
/// generated name without the request builder constructor.
/// </summary>
public interface IBuilderlessGeneratedApi
{
    /// <summary>Gets the HTTP client the implementation was created with.</summary>
    HttpClient Client { get; }
}
