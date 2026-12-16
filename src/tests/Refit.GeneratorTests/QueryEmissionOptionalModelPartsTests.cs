// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Tests how query and path emission treats models whose optional parts are absent.</summary>
public sealed class QueryEmissionOptionalModelPartsTests
{
    /// <summary>The name of the sample parameter.</summary>
    private const string ParameterName = "filter";

    /// <summary>The generated field that caches the parameter's attributes.</summary>
    private const string ProviderField = "______filterAttributeProvider";

    /// <summary>The local that holds one dictionary entry key.</summary>
    private const string KeyLocal = "entryKey";

    /// <summary>The local that holds one element or entry value.</summary>
    private const string ValueLocal = "refitQueryValue";

    /// <summary>The fully-qualified enum type used by the formatter tests.</summary>
    private const string EnumTypeName = "global::Sample.Level";

    /// <summary>The key the query model is bound to.</summary>
    private const string QueryKey = "filter";

    /// <summary>Verifies an object query parameter with no flattened properties emits no statements.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObjectQueryWithoutPropertiesAppendsNothing()
    {
        var sb = new PooledStringBuilder();
        var query = new QueryParameterModel(QueryKey, QueryParameterShape.Object, Rendering(false));

        QueryObjectEmission.AppendObjectQueryStatements(sb, CreateParameter(false), query, ProviderField, CreateEmission());

        await Assert.That(sb.ToString()).IsEmpty();
    }

    /// <summary>Verifies an indexed element with no flattened properties only declares its key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IndexedElementWithoutPropertiesDeclaresKeyOnly()
    {
        var sb = new PooledStringBuilder();
        var query = new QueryParameterModel(QueryKey, QueryParameterShape.IndexedCollection, Rendering(false));

        QueryObjectEmission.AppendIndexedElement(sb, CreateParameter(false), query, ProviderField, "index", string.Empty, CreateEmission());

        var text = sb.ToString();
        await Assert.That(text).Contains($"var {ValueLocal}_key = ");
        await Assert.That(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(1);
    }

    /// <summary>Verifies a dictionary value flattened without a dictionary model builds no prefixed key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DictionaryFlattenWithoutModelHasNoPrefix()
    {
        var sb = new PooledStringBuilder();
        var query = new QueryParameterModel(QueryKey, QueryParameterShape.Dictionary, Rendering(false));

        QueryDictionaryEmission.AppendDictionaryValueFlatten(
            sb,
            CreateParameter(false),
            query,
            ProviderField,
            CreateEmission(),
            new("entry", KeyLocal, ValueLocal, string.Empty),
            []);

        await Assert.That(sb.ToString()).DoesNotContain("_prefixed");
    }

    /// <summary>Verifies a path parameter without a value format or bindings does not need the formatting local.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PathWithoutFormatNeedsNoLocal() =>
        await Assert.That(QueryParameterEmission.PathParameterNeedsFormattingLocal(CreateParameter(false))).IsFalse();

    /// <summary>Verifies only a binding with its own rendering makes a path object need the formatting local.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PathBindingsNeedLocalOnlyWhenInline()
    {
        var formatterOnly = new PathObjectBindingModel(new(0, 1), "Id", "Id", "int", Format(InlineFormatKind.FormatterOnly), false);
        var inline = new PathObjectBindingModel(new(1, "Id".Length), "Name", "Name", "string", Format(InlineFormatKind.String), false);

        await Assert.That(QueryParameterEmission.PathParameterNeedsFormattingLocal(CreateParameter(false, [formatterOnly]))).IsFalse();
        await Assert.That(QueryParameterEmission.PathParameterNeedsFormattingLocal(CreateParameter(false, [formatterOnly, inline]))).IsTrue();
    }

    /// <summary>Verifies an enum formatter for a type with no resolved members only has the default case.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EnumFormatterWithoutMembersHasDefaultOnly()
    {
        var sb = new PooledStringBuilder();

        QueryFormatterEmission.AppendEnumFormatterSource(new(InlineFormatKind.Enum, null, EnumTypeName, false, null), "FormatLevel", sb);

        var text = sb.ToString();
        await Assert.That(text).Contains($"private static string FormatLevel({EnumTypeName} value)");
        await Assert.That(text).Contains("default:");
        await Assert.That(text).DoesNotContain("case ");
    }

    /// <summary>Verifies a value that only the URL parameter formatter can render is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FormatterOnlyValueThrows() =>
        await Assert.That(static () => QueryValueEmission.BuildInlineFormatExpression(ValueLocal, Format(InlineFormatKind.FormatterOnly), CreateEmission()))
            .ThrowsExactly<InvalidOperationException>();

    /// <summary>Creates a value format of the given kind.</summary>
    /// <param name="kind">The rendering strategy.</param>
    /// <returns>The format.</returns>
    private static InlineValueFormatModel Format(InlineFormatKind kind) => new(kind, null, "string", false, null);

    /// <summary>Creates the query value rendering used by the models.</summary>
    /// <param name="elementCanBeNull">Whether a collection element can be null.</param>
    /// <returns>The rendering.</returns>
    private static QueryValueRenderingModel Rendering(bool elementCanBeNull) =>
        new(false, false, null, elementCanBeNull, Format(InlineFormatKind.String));

    /// <summary>Creates a query parameter with no path rendering.</summary>
    /// <param name="canBeNull">Whether the parameter can be null.</param>
    /// <param name="bindings">The path object bindings, or null.</param>
    /// <returns>The parameter.</returns>
    private static RequestParameterModel CreateParameter(bool canBeNull, PathObjectBindingModel[]? bindings = null) =>
        new(
            new(ParameterName, "global::Sample.Filter", canBeNull),
            new(null, null, false, false, bindings),
            [],
            RequestParameterKind.Query,
            default,
            ParameterName,
            default);

    /// <summary>Creates emission state with fresh locals, formatter scope and member source.</summary>
    /// <returns>The emission state.</returns>
    private static QueryParameterEmission.InlineValueEmission CreateEmission() =>
        new(
            "refitQueryBuilder",
            ValueLocal,
            "refitSettings",
            "refitUseDefaultFormatting",
            "refitUseDefaultFormFormatting",
            new(new UniqueNameBuilder()),
            new PooledStringBuilder(),
            false);
}
