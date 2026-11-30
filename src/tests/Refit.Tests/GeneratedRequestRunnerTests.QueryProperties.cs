// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of query key composition and formatted collection expansion.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>The most elements a generated collection holds.</summary>
    private const int MaxCollectionElements = 5;

    /// <summary>The path the collection expansion appends to.</summary>
    private const string QueryBasePath = "/search";

    /// <summary>Gets a generator of collection elements: integers, text and nulls.</summary>
    private static Gen<object?> ElementGen { get; } = Gen.OneOf(
        Gen.Int.Select(static number => (object?)number),
        PathValueGen.Select(static text => (object?)text),
        Gen.Const(static () => (object?)null));

    /// <summary>Gets a generator of the collection formats.</summary>
    private static Gen<CollectionFormat> CollectionFormatGen { get; } =
        Gen.OneOf(CollectionFormat.Multi, CollectionFormat.Csv, CollectionFormat.Ssv, CollectionFormat.Tsv, CollectionFormat.Pipes);

    /// <summary>Verifies an explicit name is used verbatim, otherwise the key formatter runs, and the prefix is always prepended.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildQueryKey_AnyNamesAndPrefix_FollowsTheNamingRules() =>
        Gen.Select(WordGen, Gen.Select(Gen.Bool, WordGen, static (isNull, word) => isNull ? null : word), Gen.Select(Gen.Bool, WordGen, static (isNull, word) => isNull ? null : $"{word}."))
            .SampleAsync(static async (clrName, explicitName, prefix) =>
            {
                var plain = new RefitSettings();
                var custom = new RefitSettings { UrlParameterKeyFormatter = new ShoutingKeyFormatter() };

                var withDefault = GeneratedRequestRunner.BuildQueryKey(plain, clrName, explicitName, prefix);
                var withCustom = GeneratedRequestRunner.BuildQueryKey(custom, clrName, explicitName, prefix);

                using (Assert.Multiple())
                {
                    await Assert.That(withDefault).IsEqualTo($"{prefix}{explicitName ?? clrName}");
                    await Assert.That(withCustom).IsEqualTo($"{prefix}{explicitName ?? clrName.ToUpperInvariant()}");
                }
            });

    /// <summary>Verifies the form key takes the explicit name first, then the serializer name, then the formatted CLR name.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task BuildFormKey_AnyNames_PrefersExplicitThenSerializerNameThenClrName() =>
        Gen.Select(WordGen, Gen.Select(Gen.Bool, WordGen, static (isNull, word) => isNull ? null : word), Gen.Select(Gen.Bool, WordGen, static (isNull, word) => isNull ? null : word), WordGen)
            .SampleAsync(static async (clrName, explicitName, jsonName, other) =>
            {
                var custom = new RefitSettings { UrlParameterKeyFormatter = new ShoutingKeyFormatter() };

                var key = GeneratedRequestRunner.BuildFormKey(custom, clrName, explicitName, jsonName, other, other, null);

                await Assert.That(key).IsEqualTo(explicitName ?? jsonName ?? clrName.ToUpperInvariant());
            });

    /// <summary>Verifies each style maps to its own name and every other value, including undefined ones, maps to the JSON name.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task ForStyle_AnyStyleValue_MapsToTheMatchingName() =>
        Gen.Select(Gen.Int, WordGen, WordGen, WordGen).SampleAsync(static async (number, json, newtonsoft, xml) =>
        {
            FormFieldNames names = new(null, json, newtonsoft, xml);
            var style = (ContentSerializerNameStyle)number;
            var expected = style switch
            {
                ContentSerializerNameStyle.Newtonsoft => newtonsoft,
                ContentSerializerNameStyle.Xml => xml,
                _ => json,
            };

            using (Assert.Multiple())
            {
                await Assert.That(names.ForStyle(style)).IsEqualTo(expected);
                await Assert.That(names.ForStyle(ContentSerializerNameStyle.SystemTextJson)).IsEqualTo(json);
            }
        });

    /// <summary>Verifies the invariant formatting helpers match <see cref="IFormattable.ToString(string, IFormatProvider)"/> with the invariant culture.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task FormatInvariant_AnyFormattableAndFormat_MatchesInvariantToString() =>
        Gen.Select(Gen.Double, Gen.Decimal, Gen.DateTime, Gen.Guid, Gen.OneOf(null, "G", "  ", "d", "o")).SampleAsync(static async (real, money, date, guid, format) =>
        {
            var invariant = CultureInfo.InvariantCulture;

            using (Assert.Multiple())
            {
                await Assert.That(GeneratedRequestRunner.FormatInvariant(real, "F3")).IsEqualTo(real.ToString("F3", invariant));
                await Assert.That(GeneratedRequestRunner.FormatInvariant(money, "N2")).IsEqualTo(money.ToString("N2", invariant));
                await Assert.That(GeneratedRequestRunner.FormatInvariant(date, "o")).IsEqualTo(date.ToString("o", invariant));
                await Assert.That(GeneratedRequestRunner.FormatInvariant(guid, "N")).IsEqualTo(guid.ToString("N", invariant));
                await Assert.That(InvariantValueRenderer.Render(date, format)).IsEqualTo(date.ToString(string.IsNullOrWhiteSpace(format) ? null : format, invariant));
                await Assert.That(InvariantValueRenderer.Render(real, null)).IsEqualTo(real.ToString(null, invariant));
                await Assert.That(InvariantValueRenderer.Render(format ?? "text", "N")).IsEqualTo(format ?? "text");
            }
        });

    /// <summary>Verifies a rendering of an object that is not formattable is its text, or empty when that is null.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Render_ObjectThatIsNotFormattable_UsesItsToString() =>
        Gen.Select(Gen.Bool, WordGen).SampleAsync(static async (returnsNull, word) =>
        {
            var rendered = InvariantValueRenderer.Render(new PlainObject(returnsNull ? null : word), "N");

            await Assert.That(rendered).IsEqualTo(returnsNull ? string.Empty : word);
        });

    /// <summary>Verifies the default-formatter collection expansion matches adding each element through the builder.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task AddFormattedCollectionProperty_AnyCollection_MatchesTheBuilderModel() =>
        Gen.Select(ElementGen.Array[0, MaxCollectionElements], CollectionFormatGen, WordGen, Gen.Bool, Gen.Bool).SampleAsync(static async (elements, format, key, preEncoded, isNull) =>
        {
            var values = isNull ? null : elements;

            var expanded = Expand(values, format, key, preEncoded);
            var modelled = Model(values, format, key, preEncoded);

            await Assert.That(expanded).IsEqualTo(modelled);
        });

    /// <summary>Expands a collection through the runner.</summary>
    /// <param name="values">The collection, or <see langword="null"/>.</param>
    /// <param name="format">The collection format.</param>
    /// <param name="key">The query key.</param>
    /// <param name="preEncoded">Whether the values are caller-encoded.</param>
    /// <returns>The built path and query.</returns>
    private static string Expand(object?[]? values, CollectionFormat format, string key, bool preEncoded)
    {
        var builder = new GeneratedQueryStringBuilder(QueryBasePath);
        GeneratedRequestRunner.AddFormattedCollectionProperty(
            ref builder,
            new(),
            values,
            key,
            format,
            preEncoded,
            (typeof(object), GeneratedParameterAttributeProvider.Empty, typeof(string)));
        return builder.Build();
    }

    /// <summary>Builds the same collection with the builder's own collection methods.</summary>
    /// <param name="values">The collection, or <see langword="null"/>.</param>
    /// <param name="format">The collection format.</param>
    /// <param name="key">The query key.</param>
    /// <param name="preEncoded">Whether the values are caller-encoded.</param>
    /// <returns>The built path and query.</returns>
    private static string Model(object?[]? values, CollectionFormat format, string key, bool preEncoded)
    {
        var builder = new GeneratedQueryStringBuilder(QueryBasePath);
        if (values is not null)
        {
            builder.BeginCollection(key, format, preEncoded);
            foreach (var value in values)
            {
                builder.AddCollectionValue(value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture));
            }

            builder.EndCollection();
        }

        return builder.Build();
    }

    /// <summary>A key formatter that upper-cases every key.</summary>
    private sealed class ShoutingKeyFormatter : IUrlParameterKeyFormatter
    {
        /// <inheritdoc/>
        public string Format(string key) => key.ToUpperInvariant();
    }

    /// <summary>An object that is not formattable and renders as given.</summary>
    /// <param name="text">The text <see cref="ToString"/> returns.</param>
    private sealed class PlainObject(string? text)
    {
        /// <inheritdoc/>
        public override string? ToString() => text;
    }
}
