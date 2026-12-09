// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace Refit.Tests;

/// <summary>Checks Newtonsoft HTTP serialization under changing settings and encodings.</summary>
public sealed class NewtonsoftJsonContentSerializerTests
{
    /// <summary>Gets text with Unicode and JSON escape characters.</summary>
    private static Gen<string> SampleTextGen { get; } = Gen.OneOf('a', 'é', 'ÿ', '日', '\n', '\r', '\t', '\\', '"').Array[0, 25].Select(static chars => new string(chars));

    /// <summary>Verifies default and custom JSON settings preserve DTO values and nullable entries.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Serialize_ObjectGraph_RoundTripsUnderDefaultAndCustomSettings(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Int, SampleTextGen, Gen.Select(Gen.Bool, SampleTextGen, static (empty, name) => empty ? null : name).Array[0, 6], Gen.Bool)
            .SampleAsync(async (number, text, names, custom) =>
            {
                var settings = new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver(), NullValueHandling = NullValueHandling.Ignore };
                var serializer = custom ? new NewtonsoftJsonContentSerializer(settings) : new();
                var sample = new JsonPayload(number, text, names);
                using var content = serializer.ToHttpContent(sample);
                var restored = await serializer.FromHttpContentAsync<JsonPayload>(content, cancellationToken);
                var fromString = serializer.DeserializeFromString<JsonPayload>(await content.ReadAsStringAsync(cancellationToken));

                var restored2 = await Assert.That(restored).IsNotNull();
                await AssertPayloadAsync(restored2, sample);
                var fromString2 = await Assert.That(fromString).IsNotNull();
                await AssertPayloadAsync(fromString2, sample);
            });

    /// <summary>Verifies the response charset settings control decoding for UTF-16 and Latin-1 content.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task FromHttpContentAsync_DeclaredCharset_DecodesTheOriginalObject(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf(Encoding.Unicode, Encoding.Latin1), Gen.OneOf('a', 'é', 'ÿ', '"', '\\', '\r', '\n').Array[1, 20])
            .SampleAsync(async (encoding, chars) =>
            {
                var expected = new JsonPayload(1, $"é{new string(chars)}", []);
                using var content = new StringContent(JsonConvert.SerializeObject(expected), encoding, "application/json");

                var restored = await new NewtonsoftJsonContentSerializer().FromHttpContentAsync<JsonPayload>(content, cancellationToken);

                var restored2 = await Assert.That(restored).IsNotNull();
                await AssertPayloadAsync(restored2, expected);
            });

    /// <summary>Compares the scalar values and the order of all nullable elements.</summary>
    /// <param name="actual">The deserialized DTO.</param>
    /// <param name="expected">The DTO sent to the serializer.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertPayloadAsync(JsonPayload actual, JsonPayload expected)
    {
        await Assert.That((actual.Number, actual.Text)).IsEqualTo((expected.Number, expected.Text));
        await Assert.That(actual.Names.SequenceEqual(expected.Names)).IsTrue();
    }

    /// <summary>A response object with scalar fields and a nullable collection.</summary>
    /// <param name="Number">The integer field.</param>
    /// <param name="Text">The string field.</param>
    /// <param name="Names">The nullable text entries.</param>
    private sealed record JsonPayload(int Number, string Text, string?[] Names);
}
