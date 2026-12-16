// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Tests how form body emission treats value shapes that are missing the parts their kind normally carries.</summary>
public sealed class FormBodyEmissionNodeShapeTests
{
    /// <summary>A declared type whose run-time type can differ.</summary>
    private const string PolymorphicTypeName = "global::Sample.Shape";

    /// <summary>The expression of the value being emitted.</summary>
    private const string ValueExpression = "value";

    /// <summary>A literal key, which needs no local to be computed.</summary>
    private static readonly FormBodyEmission.FormKey LiteralKey = new("\"key\"", "key", true);

    /// <summary>The rendering used for every emitted node.</summary>
    private static readonly FormBodyEmission.FormValueRendering Rendering = new(null, "null", ".", false);

    /// <summary>Gets a formatted scalar element.</summary>
    private static InlineValueFormatModel IntFormat { get; } = new(InlineFormatKind.FormatterOnly, null, "int", false, null);

    /// <summary>Verifies shapes that carry no nested object report no polymorphic object.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PolymorphicObjectAbsent()
    {
        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Scalar))).IsFalse();
        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Collection, IntFormat))).IsFalse();
        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Dictionary))).IsFalse();
        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Object))).IsFalse();
    }

    /// <summary>Verifies a dictionary reports the polymorphic object of its value shape.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PolymorphicObjectInDictionary()
    {
        var polymorphic = Node(FormValueKind.Object, fields: [], polymorphicTypeName: PolymorphicTypeName);

        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Dictionary, valueNode: polymorphic))).IsTrue();
        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Dictionary, valueNode: Node(FormValueKind.Scalar)))).IsFalse();
    }

    /// <summary>Verifies an object is polymorphic by its own type name or by a nested field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PolymorphicObjectInObject()
    {
        var plainField = Field(Node(FormValueKind.Scalar));
        var polymorphicField = Field(Node(FormValueKind.Object, fields: [], polymorphicTypeName: PolymorphicTypeName));

        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Object, fields: [plainField], polymorphicTypeName: PolymorphicTypeName))).IsTrue();
        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Object, fields: [plainField, polymorphicField]))).IsTrue();
        await Assert.That(FormBodyEmission.NodeHasPolymorphicObject(Node(FormValueKind.Object, fields: [plainField]))).IsFalse();
    }

    /// <summary>Verifies a dictionary or object without its nested parts counts as having the fast path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FastPathWithoutParts()
    {
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Dictionary))).IsTrue();
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Object))).IsTrue();
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Scalar))).IsTrue();
    }

    /// <summary>Verifies a collection has the fast path only when its element format is known.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FastPathOfCollection()
    {
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Collection, IntFormat))).IsTrue();
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Collection))).IsFalse();
    }

    /// <summary>Verifies nested dictionaries and objects need every nested part to have the fast path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FastPathOfNestedShapes()
    {
        var slowCollection = Node(FormValueKind.Collection);

        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Dictionary, valueNode: slowCollection))).IsFalse();
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Dictionary, valueNode: Node(FormValueKind.Scalar)))).IsTrue();
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Object, fields: [Field(slowCollection)]))).IsFalse();
        await Assert.That(FormBodyEmission.NodeHasFastPath(Node(FormValueKind.Object, fields: [Field(Node(FormValueKind.Scalar))]))).IsTrue();
    }

    /// <summary>Verifies a value with no nested shape and no element format adds no entries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NodeWithNothingToRenderAppendsNothing()
    {
        var sb = new PooledStringBuilder();
        var context = default(FormBodyEmission.FormEmissionContext);

        FormBodyEmission.AppendFormNode(sb, Node(FormValueKind.Scalar), ValueExpression, LiteralKey, Rendering, context, string.Empty);
        FormBodyEmission.AppendFormNode(sb, Node(FormValueKind.Dictionary), ValueExpression, LiteralKey, Rendering, context, string.Empty);

        await Assert.That(sb.ToString()).IsEmpty();
    }

    /// <summary>Verifies an object without field descriptors adds no entries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObjectWithoutFieldsAppendsNothing()
    {
        var sb = new PooledStringBuilder();

        FormBodyEmission.AppendFormObject(
            sb,
            Node(FormValueKind.Object),
            ValueExpression,
            LiteralKey,
            Rendering,
            default(FormBodyEmission.FormEmissionContext),
            string.Empty);

        await Assert.That(sb.ToString()).IsEmpty();
    }

    /// <summary>Creates a value shape.</summary>
    /// <param name="kind">The shape kind.</param>
    /// <param name="elementFormat">The element format, or null.</param>
    /// <param name="valueNode">The dictionary value shape, or null.</param>
    /// <param name="fields">The object fields, or null.</param>
    /// <param name="polymorphicTypeName">The declared type name when the run-time type can differ, or null.</param>
    /// <returns>The shape.</returns>
    private static FormValueNode Node(
        FormValueKind kind,
        InlineValueFormatModel? elementFormat = null,
        FormValueNode? valueNode = null,
        FormFieldModel[]? fields = null,
        string? polymorphicTypeName = null) =>
        new(kind, false, false, elementFormat, false, valueNode, fields, polymorphicTypeName);

    /// <summary>Creates a form field that holds a nested shape.</summary>
    /// <param name="node">The field's shape.</param>
    /// <returns>The field.</returns>
    private static FormFieldModel Field(FormValueNode node) =>
        new("Value", null, null, null, null, false, true, null, null, null, null, node);
}
