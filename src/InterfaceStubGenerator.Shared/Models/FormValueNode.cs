// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit.Generator;

/// <summary>Compile-time description of one form value whose shape is more than a flat scalar.</summary>
/// <param name="Kind">How the value flattens.</param>
/// <param name="CanBeNull">Whether the value can be <see langword="null"/> and needs a guard.</param>
/// <param name="IsNullableValueType">Whether the value is a <c>Nullable&lt;T&gt;</c> requiring a <c>.Value</c> unwrap.</param>
/// <param name="ElementFormat">For a collection, the element rendering strategy, or <see langword="null"/> when each element
/// always goes through the form formatter.</param>
/// <param name="ElementCanBeNull">For a collection, whether an element can be <see langword="null"/>.</param>
/// <param name="ValueNode">For a dictionary, the shape of its values.</param>
/// <param name="Fields">For an object, its readable public properties.</param>
/// <param name="PolymorphicTypeName">For an object whose declared type can be derived from, the declared type's name. A value of
/// another run-time type is flattened by the run-time form map so its derived members are sent; <see langword="null"/> for a
/// sealed class or a struct, whose run-time type is always the declared one.</param>
internal sealed record FormValueNode(
    FormValueKind Kind,
    bool CanBeNull,
    bool IsNullableValueType,
    InlineValueFormatModel? ElementFormat,
    bool ElementCanBeNull,
    FormValueNode? ValueNode,
    FormFieldModel[]? Fields,
    string? PolymorphicTypeName = null)
{
    /// <summary>Compares all parsed values, including array contents.</summary>
    /// <param name="other">The model to compare.</param>
    /// <returns>Whether the models describe the same input.</returns>
    public bool Equals(FormValueNode? other) =>
        other is not null
        && Kind == other.Kind
        && CanBeNull == other.CanBeNull
        && IsNullableValueType == other.IsNullableValueType
        && EqualityComparer<InlineValueFormatModel?>.Default.Equals(ElementFormat, other.ElementFormat)
        && ElementCanBeNull == other.ElementCanBeNull
        && EqualityComparer<FormValueNode?>.Default.Equals(ValueNode, other.ValueNode)
        && ArraySequenceComparer<FormFieldModel>.Instance.Equals(Fields, other.Fields)
        && string.Equals(PolymorphicTypeName, other.PolymorphicTypeName, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = 0;
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetHashCode(Kind));
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetHashCode(CanBeNull));
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetHashCode(IsNullableValueType));
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetHashCode(ElementFormat));
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetHashCode(ElementCanBeNull));
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetHashCode(ValueNode));
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetSequenceHashCode(Fields));
        hash = GeneratorModelEquality.Combine(hash, GeneratorModelEquality.GetHashCode(PolymorphicTypeName));
        return hash;
    }
}
