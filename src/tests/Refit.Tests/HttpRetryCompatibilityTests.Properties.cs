// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks the byte-independent metadata and delay operations used by retries.</summary>
public sealed class HttpRetryCompatibilityTests
{
    /// <summary>The exponential backoff doubles at each step.</summary>
    private const int BackoffBase = 2;

    /// <summary>Verifies only singleton hints are read and delay math follows exponential scaling.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task RetryMathAndHints_RandomInputs_MatchIndependentModels() =>
        Gen.Select(Gen.Int[0, 20_000], Gen.Int[0, 62], Gen.OneOf(" 1 ", "2,3", string.Empty, " \t ").Array[0, 4]).SampleAsync(static async (milliseconds, power, hints) =>
        {
            using var response = new HttpResponseMessage();
            _ = response.Headers.TryAddWithoutValidation("X-Retry", hints);
            var expected = hints.Length == 1 ? hints[0].Trim() : null;
            var sample = HttpRetryCompatibility.NextJitterSample();

            await Assert.That(HttpRetryCompatibility.GetSingleHeader(response, "X-Retry")).IsEqualTo(expected);
            await Assert.That(HttpRetryCompatibility.ScaleBackoff(milliseconds, power)).IsEqualTo(milliseconds * Math.Pow(BackoffBase, power));
            await Assert.That(sample >= 0 && sample < 1).IsTrue();
        });

    /// <summary>Verifies replay copies the request method, URI, version, headers and options.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task CloneRequestMetadata_SampledHeadersAndOptions_CopiesAllValues() =>
        Gen.Int.Array[1, 8].SampleAsync(static async values =>
        {
            using var source = new HttpRequestMessage(HttpMethod.Patch, $"https://example.test/{values[0]}")
            {
                Version = System.Net.HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionOrHigher,
            };
            for (var index = 0; index < values.Length; index++)
            {
                var name = $"X-Option-{index}";
                _ = source.Headers.TryAddWithoutValidation(name, values[index].ToString(System.Globalization.CultureInfo.InvariantCulture));
                source.Options.Set(new(name), values[index]);
            }

            using var clone = HttpRetryCompatibility.CloneRequestMetadata(source);
            await Assert.That((clone.Method, clone.RequestUri, clone.Version, clone.VersionPolicy))
                .IsEqualTo((source.Method, source.RequestUri, source.Version, source.VersionPolicy));
            await Assert.That(clone.Options.SequenceEqual(source.Options)).IsTrue();
            await Assert.That(clone.Headers.Count()).IsEqualTo(source.Headers.Count());
            foreach (var header in source.Headers)
            {
                await Assert.That(clone.Headers.GetValues(header.Key).SequenceEqual(header.Value)).IsTrue();
            }
        });
}
