// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>An interface whose registered settings factory returns null; it has no Refit methods, so nothing is generated for it.</summary>
public interface INullSettingsFactoryApi
{
    /// <summary>Gets a name.</summary>
    string Name { get; }
}
