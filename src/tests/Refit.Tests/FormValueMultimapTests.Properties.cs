// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using CsCheck;
using Microsoft.AspNetCore.WebUtilities;

namespace Refit.Tests;

/// <summary>Checks form field order, encoding and bounded traversal.</summary>
public partial class FormValueMultimapTests
{
    /// <summary>A bound on path segments for a form limited to 32 object levels.</summary>
    private const int MaxFormKeyParts = 34;

    /// <summary>Gets form text with every query delimiter and non-ASCII text.</summary>
    private static Gen<string> FormTextGen { get; } = Gen.OneOf('a', '&', '=', '+', ' ', '/', 'é', '日', '%')
        .Array[0, 12].Select(static chars => new string(chars));

    /// <summary>Verifies nested dictionaries flatten in order and preserve collection values in the chosen format.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CreateUrlEncodedBodyContent_NestedDictionary_MatchesIndependentModel(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int, FormTextGen, FormTextGen.Array[0, 6], Gen.OneOf(CollectionFormat.Multi, CollectionFormat.Csv, CollectionFormat.Ssv, CollectionFormat.Tsv, CollectionFormat.Pipes))
            .SampleAsync(async (number, text, items, format) =>
            {
                var group = new Dictionary<string, object?> { ["number"] = number, ["text"] = text, ["items"] = items, ["omitted"] = null };
                var source = new Dictionary<string, object?> { ["group"] = group };
                var settings = new RefitSettings { CollectionFormat = format };
                List<KeyValuePair<string?, string?>> entries =
                [
                    new("group.number", number.ToString(CultureInfo.InvariantCulture)),
                    new("group.text", text),
                ];
                entries.AddRange(format == CollectionFormat.Multi
                    ? items.Select(static item => new KeyValuePair<string?, string?>("group.items", item))
                    : [new("group.items", string.Join(FormModelSeparator(format), items))]);
                using var expected = new FormUrlEncodedContent(entries);
                using var actual = GeneratedRequestRunner.CreateUrlEncodedBodyContent(settings, source);

                await Assert.That(await actual.ReadAsStringAsync(cancellationToken)).IsEqualTo(await expected.ReadAsStringAsync(cancellationToken));
            });

    /// <summary>Verifies graph cycles and deep dictionary chains do not grow the form indefinitely.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Flatten_DeepDictionaryAndBackReference_IsBounded() =>
        Gen.Int[35, 80].SampleAsync(static async depth =>
        {
            var root = new Dictionary<string, object?> { ["tag"] = "root" };
            var current = root;
            for (var i = 0; i < depth; i++)
            {
                var next = new Dictionary<string, object?> { ["tag"] = i, ["loop"] = root };
                current["child"] = next;
                current = next;
            }

            var fields = FormValueMultimap.Create(root, new()).ToArray();
            await Assert.That(fields[0]).IsEqualTo(new("tag", "root"));
            await Assert.That(fields.Length).IsLessThan(depth + depth);
            await Assert.That(Array.Exists(fields, static pair => pair.Key is { } key && key.Split('.').Length > MaxFormKeyParts)).IsFalse();
        });

    /// <summary>Verifies null field descriptors emit an empty value only on opt-in.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CreateFromFields_NullValues_UsesSerializeNull(CancellationToken cancellationToken) =>
        Gen.Select(FormTextGen, Gen.Bool, Gen.Bool).SampleAsync(async (text, missing, serializeNull) =>
        {
            var field = new FormField<StrongBox<string?>>(static value => value.Value, "Value", default, null, null, null, serializeNull);
            using var content = GeneratedRequestRunner.CreateUrlEncodedBodyContent(new(), new(missing ? null : text), [field]);
            var body = await content.ReadAsStringAsync(cancellationToken);
            var parsed = QueryHelpers.ParseQuery(body);

            await Assert.That(parsed.TryGetValue("Value", out var value)).IsEqualTo(!missing || serializeNull);
            if (!missing || serializeNull)
            {
                await Assert.That(value.ToString()).IsEqualTo(missing ? string.Empty : text);
            }
        });

    /// <summary>Maps a joined form format to its separator.</summary>
    /// <param name="format">The format under test.</param>
    /// <returns>The delimiter for the model.</returns>
    private static char FormModelSeparator(CollectionFormat format) => format switch
    {
        CollectionFormat.Ssv => ' ',
        CollectionFormat.Tsv => '\t',
        CollectionFormat.Pipes => '|',
        _ => ',',
    };
}
