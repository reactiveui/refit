// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Verifies the form value shape reports a difference in any single member, which incremental caching relies on.</summary>
public sealed class FormValueNodeEqualityTests
{
    /// <summary>A scalar rendering used as the element and entry format.</summary>
    private static readonly InlineValueFormatModel Format = new(InlineFormatKind.String, null, "string", false, null);

    /// <summary>A field used as an object child.</summary>
    private static readonly FormFieldModel Field = new("Name", null, null, null, null, false, true, Format, null, null, null);

    /// <summary>The scalar entry shape nested inside the baseline.</summary>
    private static readonly FormValueNode Entry = new(FormValueKind.Scalar, true, false, Format, false, null, null);

    /// <summary>The shape every case is compared against.</summary>
    private static readonly FormValueNode Baseline = new(FormValueKind.Object, true, false, Format, true, Entry, [Field]);

    /// <summary>Verifies two shapes with the same members are equal and hash alike.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task EqualShapesAreEqualAndHashAlike()
    {
        var copy = Baseline with { Fields = [Field] };

        await Assert.That(copy.Equals(Baseline)).IsTrue();
        await Assert.That(copy.GetHashCode()).IsEqualTo(Baseline.GetHashCode());
        await Assert.That(Baseline.Equals(null)).IsFalse();
    }

    /// <summary>Verifies a change to any single member makes the shapes differ.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task EveryMemberDifferenceIsDetected()
    {
        await Assert.That(Baseline.Equals(Baseline with { Kind = FormValueKind.Dictionary })).IsFalse();
        await Assert.That(Baseline.Equals(Baseline with { CanBeNull = false })).IsFalse();
        await Assert.That(Baseline.Equals(Baseline with { IsNullableValueType = true })).IsFalse();
        await Assert.That(Baseline.Equals(Baseline with { ElementFormat = null })).IsFalse();
        await Assert.That(Baseline.Equals(Baseline with { ElementCanBeNull = false })).IsFalse();
        await Assert.That(Baseline.Equals(Baseline with { ValueNode = null })).IsFalse();
        await Assert.That(Baseline.Equals(Baseline with { Fields = [] })).IsFalse();
        await Assert.That(Baseline.Equals(Baseline with { PolymorphicTypeName = "global::Sample.Base" })).IsFalse();
    }

    /// <summary>Verifies a field's nested shape and delimiter take part in the field's equality.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task FieldNodeAndDelimiterDifferencesAreDetected()
    {
        var nested = Field with { Node = Baseline, NestedDelimiter = "-" };

        await Assert.That(nested.Equals(Field)).IsFalse();
        await Assert.That(nested.Equals(Field with { Node = Baseline, NestedDelimiter = "-" })).IsTrue();
        await Assert.That(nested.Equals(Field with { Node = Baseline, NestedDelimiter = "_" })).IsFalse();
    }
}
