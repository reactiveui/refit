// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit.Generator.Benchmarks;

/// <summary>The corpus sizes the end-to-end and transform benchmarks sweep across.</summary>
public enum CorpusSize
{
    /// <summary>A single small CRUD interface.</summary>
    Small = 0,

    /// <summary>A handful of varied interfaces.</summary>
    Medium = 1,

    /// <summary>Many interfaces with many methods each.</summary>
    Large = 2,

    /// <summary>Form bodies with nested objects, collections, dictionaries and enums.</summary>
    FormHeavy = 3,
}
