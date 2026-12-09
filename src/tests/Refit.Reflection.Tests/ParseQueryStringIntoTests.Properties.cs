// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Web;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks the reflection query parser and formatter against independent models.</summary>
public sealed partial class ParseQueryStringIntoTests
{
    /// <summary>Gets raw query components, including both valid and incomplete percent escapes.</summary>
    private static Gen<string> RawComponentGen { get; } = Gen.OneOf(string.Empty, "a", "A", "b", " ", "+", "é", "%20", "%41", "%26", "%ff", "%", "%z");

    /// <summary>Verifies that parsing matches the framework parser and inserts parsed entries before pending values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ParseQueryStringInto_RawQuery_MatchesFrameworkParser() =>
        Gen.Select(
                Gen.Bool,
                Gen.Select(RawComponentGen, RawComponentGen, Gen.Bool, static (key, value, hasEquals) => hasEquals ? $"{key}={value}" : key).Array[0, 12],
                static (leadingQuestion, parts) => (leadingQuestion ? "?" : string.Empty) + string.Join('&', parts))
            .SampleAsync(static async raw =>
            {
                QueryParameterEntry[] pending = [new("pending", "first"), new("pending", "second")];
                List<QueryParameterEntry>? entries = [.. pending];
                var parsed = HttpUtility.ParseQueryString(raw);
                var expected = parsed.AllKeys.OfType<string>().Where(static key => !string.IsNullOrWhiteSpace(key))
                    .Select(key => new QueryParameterEntry(key, parsed[key])).Concat(pending);

                RequestBuilderImplementation.ParseQueryStringInto(raw, ref entries);

                await Assert.That(entries is not null && entries.SequenceEqual(expected)).IsTrue();
            });

    /// <summary>Verifies that escaping preserves distinct keys and values and omits null entries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CreateQueryString_DistinctKeys_RoundTripsWithoutNullValues() =>
        Gen.Select(RawComponentGen, RawComponentGen, Gen.Bool).Array[1, 12].SampleAsync(static async values =>
        {
            var entries = values.Select(static (tuple, index) => new QueryParameterEntry($"{index}&=# {tuple.Item1}", tuple.Item3 ? null : $"&=# {tuple.Item2}")).ToList();
            var expected = entries.Where(static entry => entry.Value is not null).ToArray();
            var query = RequestBuilderImplementation.CreateQueryString(entries);
            List<QueryParameterEntry>? parsed = [];

            RequestBuilderImplementation.ParseQueryStringInto(query, ref parsed);

            // The filter above leaves only entries with a value.
            var encoded = string.Join('&', expected.Select(static entry => $"{Uri.EscapeDataString(entry.Key)}={Uri.EscapeDataString(entry.Value ?? string.Empty)}"));
            await Assert.That(query).IsEqualTo(encoded.Length == 0 ? string.Empty : $"?{encoded}");
            await Assert.That(parsed is not null && parsed.SequenceEqual(expected)).IsTrue();
        });
}
