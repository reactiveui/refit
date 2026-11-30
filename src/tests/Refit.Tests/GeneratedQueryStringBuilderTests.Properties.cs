// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of the query string builder against a list-of-pairs model.</summary>
public sealed partial class GeneratedQueryStringBuilderTests
{
    /// <summary>The most operations a generated sequence holds.</summary>
    private const int MaxOperations = 6;

    /// <summary>The most elements a generated collection holds.</summary>
    private const int MaxElements = 4;

    /// <summary>The kind number of an <c>Add</c> operation.</summary>
    private const int AddKind = 0;

    /// <summary>The kind number of an <c>AddPreEscapedKey</c> operation.</summary>
    private const int PreEscapedKeyKind = 1;

    /// <summary>The kind number of an <c>AddFlag</c> operation.</summary>
    private const int FlagKind = 2;

    /// <summary>The kind number of a collection operation.</summary>
    private const int CollectionKind = 3;

    /// <summary>The longest rendering of the custom formattable, past the builder's stack buffer.</summary>
    private const int MaxRenderedLength = 400;

    /// <summary>Gets a generator of text with query delimiters, escapes, non-ASCII characters and surrogates.</summary>
    private static Gen<string> QueryTextGen { get; } =
        Gen.OneOf(Gen.Char[' ', '~'], Gen.OneOf('&', '=', '#', '+', '%', 'é', '日', '\ud800', '\t'))
            .Array[0, 12].Select(static characters => new string(characters));

    /// <summary>Gets a generator of text that is sometimes null.</summary>
    private static Gen<string?> OptionalTextGen { get; } =
        Gen.Select(Gen.Bool, QueryTextGen, static (isNull, text) => isNull ? null : text);

    /// <summary>Gets a generator of relative paths, some of which already carry a query.</summary>
    private static Gen<string> PathGen { get; } =
        Gen.Select(Gen.Char['a', 'z'].Array[0, 6], Gen.Bool, static (letters, withQuery) => withQuery ? $"/{new string(letters)}?t=1" : $"/{new string(letters)}");

    /// <summary>Gets a generator of collection formats.</summary>
    private static Gen<CollectionFormat> FormatGen { get; } =
        Gen.OneOf(CollectionFormat.Multi, CollectionFormat.Csv, CollectionFormat.Ssv, CollectionFormat.Tsv, CollectionFormat.Pipes);

    /// <summary>Gets a generator of query operations.</summary>
    private static Gen<QueryOperation> OperationGen { get; } = Gen.Select(
        Gen.Int[AddKind, CollectionKind],
        QueryTextGen,
        OptionalTextGen,
        Gen.Bool,
        FormatGen,
        OptionalTextGen.Array[0, MaxElements],
        static (kind, name, value, preEncoded, format, elements) => new QueryOperation(kind, name, value, preEncoded, format, elements));

    /// <summary>Verifies any sequence of operations builds exactly the query the model lists, with the right separators and the path kept when nothing is added.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Build_AnyOperationSequence_MatchesTheModel() =>
        Gen.Select(PathGen, OperationGen.Array[0, MaxOperations]).SampleAsync(static async (path, operations) =>
        {
            var built = Run(path, operations);
            var expected = Expected(path, operations);

            using (Assert.Multiple())
            {
                await Assert.That(built).IsEqualTo(expected ?? path);
                await Assert.That(ReferenceEquals(built, path)).IsEqualTo(expected is null);
            }
        });

    /// <summary>Verifies span-formatted values give the same query as formatting the text first, for several types and formats.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task AddFormatted_AnyValueAndFormat_MatchesAddOfTheInvariantText() =>
        Gen.Select(Gen.Int, Gen.Double, Gen.Decimal, Gen.DateTime, Gen.Guid, Gen.Bool, QueryTextGen)
            .SampleAsync(static async (number, real, money, date, guid, preEncoded, name) =>
            {
                using (Assert.Multiple())
                {
                    await Assert.That(FormattedMatches(name, number, "D5", preEncoded)).IsTrue();
                    await Assert.That(FormattedMatches(name, number, null, preEncoded)).IsTrue();
                    await Assert.That(FormattedMatches(name, real, "F2", preEncoded)).IsTrue();
                    await Assert.That(FormattedMatches(name, money, "N3", preEncoded)).IsTrue();
                    await Assert.That(FormattedMatches(name, date, "o", preEncoded)).IsTrue();
                    await Assert.That(FormattedMatches(name, guid, "B", preEncoded)).IsTrue();
                }
            });

    /// <summary>Verifies a value longer than the builder's stack buffer is formatted and escaped in full.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task AddFormatted_ValueLongerThanTheStackBuffer_MatchesAddOfTheText() =>
        Gen.Select(Gen.Int[0, MaxRenderedLength], Gen.Bool, QueryTextGen, Gen.OneOf('a', ' ', 'é')).SampleAsync(static async (length, preEncoded, name, fill) =>
        {
            var value = new LongFormattable(length, fill);

            using (Assert.Multiple())
            {
                await Assert.That(FormattedMatches(name, value, null, preEncoded)).IsTrue();
                await Assert.That(CollectionFormattedMatches(name, value, length)).IsTrue();
            }
        });

    /// <summary>Verifies the formatted collection element methods match the text overload under every collection format.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task AddCollectionValueFormatted_AnyFormat_MatchesAddCollectionValue() =>
        Gen.Select(QueryTextGen, FormatGen, Gen.Int.Array[0, MaxElements], Gen.Bool)
            .SampleAsync(static async (name, format, numbers, preEncoded) =>
        {
            var builder = new GeneratedQueryStringBuilder(Path);
            builder.BeginCollection(name, format, preEncoded);
            foreach (var number in numbers)
            {
                builder.AddCollectionValueFormatted(number);
            }

            builder.EndCollection();
            var formatted = builder.Build();

            string?[] texts = [.. numbers.Select(static number => number.ToString(CultureInfo.InvariantCulture))];
            await Assert.That(formatted).IsEqualTo(Run(Path, [new(CollectionKind, name, null, preEncoded, format, texts)]));
        });

    /// <summary>Runs the operations through the builder.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="operations">The operations.</param>
    /// <returns>The built path and query.</returns>
    private static string Run(string path, QueryOperation[] operations)
    {
        var builder = new GeneratedQueryStringBuilder(path);
        foreach (var operation in operations)
        {
            Apply(ref builder, operation);
        }

        return builder.Build();
    }

    /// <summary>Applies one operation to the builder.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="operation">The operation.</param>
    private static void Apply(ref GeneratedQueryStringBuilder builder, QueryOperation operation)
    {
        switch (operation.Kind)
        {
            case AddKind:
                {
                    builder.Add(operation.Name, operation.Value, operation.PreEncoded);
                    break;
                }

            case PreEscapedKeyKind:
                {
                    builder.AddPreEscapedKey(operation.Name, operation.Value, operation.PreEncoded);
                    break;
                }

            case FlagKind:
                {
                    builder.AddFlag(operation.Value, operation.PreEncoded);
                    break;
                }

            default:
                {
                    builder.BeginCollection(operation.Name, operation.Format, operation.PreEncoded);
                    foreach (var element in operation.Elements)
                    {
                        builder.AddCollectionValue(element);
                    }

                    builder.EndCollection();
                    break;
                }
        }
    }

    /// <summary>Computes the query the operations should build.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="operations">The operations.</param>
    /// <returns>The built text, or <see langword="null"/> when nothing is appended.</returns>
    private static string? Expected(string path, QueryOperation[] operations)
    {
        var parts = operations.SelectMany(ExpectedParts).ToList();
        if (parts.Count == 0)
        {
            return null;
        }

        return path + (path.Contains('?') ? '&' : '?') + string.Join('&', parts);
    }

    /// <summary>Lists the key and value pairs, or flag, one operation appends.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The query parts.</returns>
    private static List<string> ExpectedParts(QueryOperation operation)
    {
        var encoded = operation.PreEncoded;
        if (operation.Kind == FlagKind)
        {
            return operation.Value is null ? [] : [Part(operation.Value, encoded)];
        }

        var key = operation.Kind == PreEscapedKeyKind ? operation.Name : Part(operation.Name, encoded);
        if (operation.Kind != CollectionKind)
        {
            return operation.Value is null ? [] : [$"{key}={Part(operation.Value, encoded)}"];
        }

        if (operation.Format == CollectionFormat.Multi)
        {
            return [.. operation.Elements.Where(static element => element is not null).Select(element => $"{key}={Part(element!, encoded)}")];
        }

        var delimiter = GeneratedRequestRunner.CollectionDelimiter(operation.Format);
        return [$"{key}={Part(string.Join(delimiter, operation.Elements.Select(static element => element ?? string.Empty)), encoded)}"];
    }

    /// <summary>Escapes a query component unless it is caller-encoded.</summary>
    /// <param name="text">The component.</param>
    /// <param name="preEncoded">Whether the component is appended verbatim.</param>
    /// <returns>The component as it appears in the query.</returns>
    private static string Part(string text, bool preEncoded) => preEncoded ? text : Uri.EscapeDataString(text);

    /// <summary>Checks the formatted overloads give the same query as the text overload.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The query key.</param>
    /// <param name="value">The value.</param>
    /// <param name="format">The format.</param>
    /// <param name="preEncoded">Whether the value is caller-encoded.</param>
    /// <returns><see langword="true"/> when both overloads agree.</returns>
    private static bool FormattedMatches<T>(string name, T value, string? format, bool preEncoded)
        where T : ISpanFormattable
    {
        var text = value.ToString(format, CultureInfo.InvariantCulture);
        var viaText = new GeneratedQueryStringBuilder(Path);
        viaText.Add(name, text, preEncoded);
        var viaSpan = new GeneratedQueryStringBuilder(Path);
        viaSpan.AddFormatted(name, value, format, preEncoded);
        var viaPreEscapedKey = new GeneratedQueryStringBuilder(Path);
        viaPreEscapedKey.AddFormattedPreEscapedKey(Uri.EscapeDataString(name), value, format, preEncoded);
        var viaTextPreEscapedKey = new GeneratedQueryStringBuilder(Path);
        viaTextPreEscapedKey.AddPreEscapedKey(Uri.EscapeDataString(name), text, preEncoded);

        return viaText.Build() == viaSpan.Build() && viaPreEscapedKey.Build() == viaTextPreEscapedKey.Build();
    }

    /// <summary>Checks a formatted collection element joins the same as its text under the comma format.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The query key.</param>
    /// <param name="value">The element.</param>
    /// <param name="count">The number of times the element is added.</param>
    /// <returns><see langword="true"/> when both overloads agree.</returns>
    private static bool CollectionFormattedMatches<T>(string name, T value, int count)
        where T : ISpanFormattable
    {
        var text = value.ToString(null, CultureInfo.InvariantCulture);
        var viaText = new GeneratedQueryStringBuilder(Path);
        var viaSpan = new GeneratedQueryStringBuilder(Path);
        viaText.BeginCollection(name, CollectionFormat.Csv, false);
        viaSpan.BeginCollection(name, CollectionFormat.Csv, false);
        for (var i = 0; i < count % MaxElements; i++)
        {
            viaText.AddCollectionValue(text);
            viaSpan.AddCollectionValueFormatted(value);
        }

        viaText.EndCollection();
        viaSpan.EndCollection();
        return viaText.Build() == viaSpan.Build();
    }

    /// <summary>A value whose rendering is a run of characters that need escaping, as long as requested.</summary>
    /// <param name="length">The length of the rendering.</param>
    /// <param name="fill">The character the rendering repeats.</param>
    private readonly struct LongFormattable(int length, char fill) : ISpanFormattable
    {
        /// <inheritdoc/>
        public string ToString(string? format, IFormatProvider? formatProvider) => new(fill, length);

        /// <inheritdoc/>
        public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
        {
            if (destination.Length < length)
            {
                charsWritten = 0;
                return false;
            }

            destination[..length].Fill(fill);
            charsWritten = length;
            return true;
        }
    }

    /// <summary>One generated builder operation.</summary>
    /// <param name="Kind">The kind of operation.</param>
    /// <param name="Name">The key.</param>
    /// <param name="Value">The value, or flag name, which may be <see langword="null"/>.</param>
    /// <param name="PreEncoded">Whether the text is caller-encoded.</param>
    /// <param name="Format">The collection format.</param>
    /// <param name="Elements">The collection elements.</param>
    private sealed record QueryOperation(int Kind, string Name, string? Value, bool PreEncoded, CollectionFormat Format, string?[] Elements);
}
