// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of how problem-details bodies are read, whatever the server sends.</summary>
public sealed class ValidationApiExceptionTests
{
    /// <summary>The deepest generated nesting, well past the depth the JSON reader accepts.</summary>
    private const int MaxNesting = 200;

    /// <summary>The shortest run of digits that no 64-bit integer can hold.</summary>
    private const int OversizedDigits = 20;

    /// <summary>The longest run of digits generated for an oversized integer.</summary>
    private const int MaxOversizedDigits = 40;

    /// <summary>Gets a generator of JSON literals that are not strings.</summary>
    private static Gen<string> RawLiteralGen { get; } =
        Gen.OneOf("1", "-2.50", "true", "false", "null", "{\"a\":[1,2]}", "[]", "1e3");

    /// <summary>Verifies a written document is read back field for field, with member names matched without regard to case.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task DeserializeProblemDetails_AnyDocument_RoundTripsEveryField() =>
        GeneratedProblemDetails.Generator.SampleAsync(static async document =>
        {
            var problem = ValidationApiException.DeserializeProblemDetails(document.ToJson());

            using (Assert.Multiple())
            {
                await Assert.That(problem.Type).IsEqualTo(document.Type);
                await Assert.That(problem.Title).IsEqualTo(document.Title);
                await Assert.That(problem.Status).IsEqualTo(document.Status ?? 0);
                await Assert.That(problem.Detail).IsEqualTo(document.Detail);
                await Assert.That(problem.Instance).IsEqualTo(document.Instance);
                await Assert.That(problem.Errors.Count).IsEqualTo(document.Errors.Count);
                await Assert.That(problem.Extensions.Count).IsEqualTo(document.Extensions.Count);
                foreach (var (field, messages) in document.Errors)
                {
                    await Assert.That(problem.Errors[field].SequenceEqual(messages)).IsTrue();
                }

                foreach (var (name, value) in document.Extensions)
                {
                    await Assert.That(problem.Extensions[name]).IsEqualTo(value);
                    await Assert.That(problem.Extensions[name].GetType()).IsEqualTo(value.GetType());
                }
            }
        });

    /// <summary>Verifies arbitrary text, truncated documents and deep nesting only ever raise the documented exceptions.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task DeserializeProblemDetails_HostileText_ThrowsOnlyDocumentedExceptions()
    {
        var truncated = Gen.Select(GeneratedProblemDetails.Generator, Gen.Double[0, 1], static (document, fraction) =>
        {
            var json = document.ToJson();
            return json[..(int)(fraction * (json.Length - 1))];
        });
        var nested = Gen.Select(Gen.Int[1, MaxNesting], Gen.OneOf("[", "{\"x\":"), static (depth, opener) =>
            string.Concat(Enumerable.Repeat(opener, depth)));

        await Assert.That(() => Gen.OneOf(GeneratedProblemDetails.TextGen, truncated, nested).Sample(static text =>
        {
            _ = Reads(text);
            return true;
        })).ThrowsNothing();
    }

    /// <summary>Verifies an array gives one message per element, a null gives none and any other value gives one.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task ReadErrorMessages_AnyValue_GivesOneMessagePerElement() =>
        Gen.Select(GeneratedProblemDetails.TextGen.Array[0, 5], RawLiteralGen.Array[0, 5]).SampleAsync(static async (strings, literals) =>
        {
            List<string> elements = [.. strings.Select(static text => JsonSerializer.Serialize(text)), .. literals];
            List<string> expected = [.. strings, .. literals];

            var fromArray = ValidationApiException.ReadErrorMessages(JsonElement.Parse($"[{string.Join(',', elements)}]"));

            using (Assert.Multiple())
            {
                await Assert.That(fromArray.SequenceEqual(expected)).IsTrue();
                await Assert.That(ValidationApiException.ReadErrorMessages(JsonElement.Parse("null"))).IsEmpty();
                foreach (var scalar in strings)
                {
                    await Assert.That(ValidationApiException.ReadErrorMessages(JsonElement.Parse(JsonSerializer.Serialize(scalar)))).IsEquivalentTo(new[] { scalar });
                }

                foreach (var literal in literals.Where(static literal => literal != "null" && literal != "[]"))
                {
                    await Assert.That(ValidationApiException.ReadErrorMessages(JsonElement.Parse(literal))).IsEquivalentTo(new[] { literal });
                }
            }
        });

    /// <summary>Verifies extension numbers read as long when they fit and as double when they do not.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task ReadExtensionValue_AnyNumber_IsLongWhenItFitsAndDoubleOtherwise() =>
        Gen.Select(Gen.Long, Gen.Int[OversizedDigits, MaxOversizedDigits]).SampleAsync(static async (integer, digits) =>
        {
            var oversized = $"1{new string('0', digits)}";

            using (Assert.Multiple())
            {
                await Assert.That(ValidationApiException.ReadExtensionValue(JsonElement.Parse(integer.ToString(System.Globalization.CultureInfo.InvariantCulture)))).IsEqualTo(integer);
                await Assert.That(ValidationApiException.ReadExtensionValue(JsonElement.Parse(oversized))).IsTypeOf<double>();
            }
        });

    /// <summary>Verifies extension values that are neither primitives nor dates are kept as cloned JSON.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task ReadExtensionValue_ObjectsArraysAndNull_AreKeptAsJson() =>
        Gen.OneOf("null", "{\"a\":[1,2]}", "[]", "[true,\"x\"]").SampleAsync(static async literal =>
        {
            var value = ValidationApiException.ReadExtensionValue(JsonElement.Parse(literal));

            await Assert.That(value).IsTypeOf<JsonElement>();
            await Assert.That(((JsonElement)value).GetRawText()).IsEqualTo(literal);
        });

    /// <summary>Reads text as problem details, treating the documented failures as a refusal.</summary>
    /// <param name="text">The text to read.</param>
    /// <returns><see langword="true"/> when the text was read; <see langword="false"/> when it was refused.</returns>
    private static bool Reads(string text)
    {
        try
        {
            _ = ValidationApiException.DeserializeProblemDetails(text);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }
}
