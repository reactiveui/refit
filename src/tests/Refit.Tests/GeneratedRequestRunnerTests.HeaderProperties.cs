// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of how generated requests set headers from hostile names and values.</summary>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>The address of the requests the header properties build.</summary>
    private const string ExampleUri = "https://example.test/";

    /// <summary>Gets a generator of text with line breaks, NUL, non-ASCII characters and lone surrogates.</summary>
    private static Gen<string> HostileTextGen { get; } =
        Gen.OneOf(Gen.Char[' ', '~'], Gen.OneOf('\r', '\n', '\0', '\t', '\ud800', '\udfff', 'é', '日'))
            .Array[0, 24].Select(static characters => new string(characters));

    /// <summary>Gets a generator of header names that are valid tokens, some of which are content headers.</summary>
    private static Gen<string> KnownNameGen { get; } =
        Gen.OneOf("X-Custom", "x-custom", "Accept", "Authorization", "Content-Type", "content-type", "Content-Language", "X-Other");

    /// <summary>Gets a generator of header values that no parser rejects.</summary>
    private static Gen<string> PlainValueGen { get; } =
        Gen.Char['a', 'z'].Array[1, 8].Select(static characters => new string(characters));

    /// <summary>Gets a generator of request methods, with and without a body.</summary>
    private static Gen<HttpMethod> MethodGen { get; } =
        Gen.OneOf(HttpMethod.Get, HttpMethod.Head, HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete);

    /// <summary>Verifies unvalidated headers never throw and never store a line break, whatever the name and value.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task SetHeader_HostileNameAndValueWithoutValidation_NeverThrowsAndStoresNoLineBreak() =>
        Gen.Select(HostileTextGen, HostileTextGen, MethodGen).SampleAsync(static async (name, value, method) =>
        {
            using HttpRequestMessage request = new(method, ExampleUri);

            GeneratedRequestRunner.SetHeader(request, name, value, false);

            await Assert.That(StoredText(request).Exists(static text => text.Contains('\r') || text.Contains('\n'))).IsFalse();
        });

    /// <summary>Verifies validated headers refuse a bad name or value only with <see cref="FormatException"/>, and never store a line break.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task SetHeader_HostileNameAndValueWithValidation_ThrowsOnlyFormatException() =>
        Gen.Select(HostileTextGen, HostileTextGen, MethodGen).SampleAsync(static async (name, value, method) =>
        {
            using HttpRequestMessage request = new(method, ExampleUri);

            _ = TrySetValidated(request, name, value);

            await Assert.That(StoredText(request).Exists(static text => text.Contains('\r') || text.Contains('\n'))).IsFalse();
        });

    /// <summary>Verifies a null value removes the header from the request and the content, whichever collection held it.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task SetHeader_NullValue_RemovesTheHeader() =>
        Gen.Select(KnownNameGen, PlainValueGen, MethodGen).SampleAsync(static async (name, value, method) =>
        {
            using HttpRequestMessage request = new(method, ExampleUri);
            GeneratedRequestRunner.SetHeader(request, name, value, false);

            GeneratedRequestRunner.SetHeader(request, name, null, false);

            using (Assert.Multiple())
            {
                await Assert.That(HttpHeaderApplier.ContainsHeader(request.Headers, name)).IsFalse();
                await Assert.That(request.Content is null || !HttpHeaderApplier.ContainsHeader(request.Content.Headers, name)).IsTrue();
            }
        });

    /// <summary>Verifies the last value set for a header wins, whatever the order and casing of the names.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task SetHeader_RepeatedNames_KeepsTheLastValue() =>
        Gen.Select(Gen.Select(KnownNameGen, PlainValueGen).List[1, 8], Gen.OneOf(HttpMethod.Post, HttpMethod.Put)).SampleAsync(static async (writes, method) =>
        {
            using HttpRequestMessage request = new(method, ExampleUri);
            Dictionary<string, string> model = [with(StringComparer.OrdinalIgnoreCase)];

            foreach (var (name, value) in writes)
            {
                GeneratedRequestRunner.SetHeader(request, name, value, false);
                model[name] = value;
            }

            using (Assert.Multiple())
            {
                foreach (var (name, value) in model)
                {
                    await Assert.That(StoredValues(request, name).SequenceEqual([value])).IsTrue();
                }

                await Assert.That(request.Content).IsNotNull();
            }
        });

    /// <summary>Verifies bodyless methods never gain content from a header, and other methods gain empty content.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task SetHeader_AnyMethod_CreatesContentOnlyForMethodsWithABody() =>
        Gen.Select(KnownNameGen, PlainValueGen, MethodGen).SampleAsync(static async (name, value, method) =>
        {
            using HttpRequestMessage request = new(method, ExampleUri);

            GeneratedRequestRunner.SetHeader(request, name, value, false);

            await Assert.That(request.Content is null).IsEqualTo(GeneratedRequestRunner.IsBodyless(method));
        });

    /// <summary>Verifies adding a header collection matches setting each pair in order.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task AddHeaderCollection_AnyDictionary_MatchesSettingEachPair() =>
        Gen.Select(Gen.Dictionary(HostileTextGen, HostileTextGen)[0, 5], MethodGen).SampleAsync(static async (headers, method) =>
        {
            using HttpRequestMessage collected = new(method, ExampleUri);
            using HttpRequestMessage individual = new(method, ExampleUri);

            GeneratedRequestRunner.AddHeaderCollection(collected, headers, false);
            foreach (var (name, value) in headers)
            {
                GeneratedRequestRunner.SetHeader(individual, name, value, false);
            }

            await Assert.That(StoredText(collected).SequenceEqual(StoredText(individual))).IsTrue();
        });

    /// <summary>Sets a validated header, treating <see cref="FormatException"/> as the documented refusal.</summary>
    /// <param name="request">The request to modify.</param>
    /// <param name="name">The header name.</param>
    /// <param name="value">The header value.</param>
    /// <returns><see langword="true"/> when the header was accepted.</returns>
    private static bool TrySetValidated(HttpRequestMessage request, string name, string value)
    {
        try
        {
            GeneratedRequestRunner.SetHeader(request, name, value, true);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Lists every stored header name and raw value of the request and its content.</summary>
    /// <param name="request">The request to inspect.</param>
    /// <returns>The names and values, in storage order.</returns>
    private static List<string> StoredText(HttpRequestMessage request)
    {
        List<string> text = [];
        foreach (var header in request.Headers.NonValidated)
        {
            text.Add(header.Key);
            text.AddRange(header.Value);
        }

        if (request.Content is not null)
        {
            foreach (var header in request.Content.Headers.NonValidated)
            {
                text.Add(header.Key);
                text.AddRange(header.Value);
            }
        }

        return text;
    }

    /// <summary>Lists the raw values stored for one header in the request or its content.</summary>
    /// <param name="request">The request to inspect.</param>
    /// <param name="name">The header name.</param>
    /// <returns>The stored values.</returns>
    private static List<string> StoredValues(HttpRequestMessage request, string name)
    {
        List<string> values = [];
        if (request.Headers.NonValidated.TryGetValues(name, out var requestValues))
        {
            values.AddRange(requestValues);
        }

        if (request.Content is not null && request.Content.Headers.NonValidated.TryGetValues(name, out var contentValues))
        {
            values.AddRange(contentValues);
        }

        return values;
    }
}
