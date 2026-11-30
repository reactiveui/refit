// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit.Generator;

/// <summary>Classifies how a form-url-encoded value is flattened into key/value entries at compile time.</summary>
internal enum FormValueKind
{
    /// <summary>A simple value rendered through the form formatter under the field's key.</summary>
    Scalar = 0,

    /// <summary>A collection whose elements are rendered, then repeated or joined per the collection format.</summary>
    Collection = 1,

    /// <summary>A dictionary whose entries become <c>key.entryKey</c> fields.</summary>
    Dictionary = 2,

    /// <summary>A nested object whose readable public properties become <c>key.property</c> fields.</summary>
    Object = 3,
}
