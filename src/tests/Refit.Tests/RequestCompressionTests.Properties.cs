// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks that supported content codings round-trip the complete request body.</summary>
public partial class RequestCompressionTests
{
    /// <summary>Verifies emitted encoding matches the codec that recovers the original bytes.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Wrap_PayloadAndLevel_RoundTripsThroughFrameworkCodec(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array[0, 262_144], Gen.Enum<CompressionLevel>()).SampleAsync(
            async (bytes, level) =>
            {
                await AssertCodingRoundTripAsync(bytes, level, RequestCompression.GZip, "gzip", cancellationToken);
                await AssertCodingRoundTripAsync(bytes, level, RequestCompression.Brotli, "br", cancellationToken);
#if NET11_0_OR_GREATER
                await AssertCodingRoundTripAsync(bytes, level, RequestCompression.Zstandard, "zstd", cancellationToken);
#endif
            },
            iter: 30);

    /// <summary>Verifies undefined content codings are not mislabeled or silently passed through.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Wrap_UndefinedCoding_IsRejected() =>
        Gen.Int[(int)RequestCompression.Zstandard + 1, int.MaxValue].SampleAsync(static async value =>
        {
            var coding = (RequestCompression)value;
            using var content = new ByteArrayContent([]);

            await Assert.That(() => RequestContentCoding.Token(coding)).Throws<PlatformNotSupportedException>();
            await Assert.That(() => RequestContentCoding.Wrap(content, new(), coding, CompressionLevel.Optimal)).Throws<PlatformNotSupportedException>();
        });

    /// <summary>Verifies settings supply the coding and level only when a parameter selects the default coding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Resolve_SettingsAndParameterCoding_MatchesPrecedence() =>
        Gen.Select(Gen.Enum<RequestCompression>(), Gen.Enum<RequestCompression>(), Gen.Enum<CompressionLevel>(), Gen.Enum<CompressionLevel>())
            .SampleAsync(static async (settingsCoding, parameterCoding, settingsLevel, parameterLevel) =>
            {
                var settings = new RefitSettings { RequestCompression = settingsCoding, RequestCompressionLevel = settingsLevel };
                var expected = parameterCoding == RequestCompression.Default ? (settingsCoding, settingsLevel) : (parameterCoding, parameterLevel);
                await Assert.That(RequestContentCoding.Resolve(settings, parameterCoding, parameterLevel)).IsEqualTo(expected);
            });

    /// <summary>Encodes a request body and decodes it with the corresponding framework stream.</summary>
    /// <param name="bytes">The unencoded body.</param>
    /// <param name="level">The requested compression level.</param>
    /// <param name="coding">The coding under test.</param>
    /// <param name="encodingName">The HTTP encoding token.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The requested coding has no decoder on this framework.</exception>
    private static async Task AssertCodingRoundTripAsync(byte[] bytes, CompressionLevel level, RequestCompression coding, string encodingName, CancellationToken cancellationToken)
    {
        using var original = new ByteArrayContent(bytes);
        using var compressed = RequestContentCoding.Wrap(original, new(), coding, level);
        await using var source = await compressed.ReadAsStreamAsync(cancellationToken);
        await using Stream decoder = coding switch
        {
            RequestCompression.GZip => new GZipStream(source, CompressionMode.Decompress),
            RequestCompression.Brotli => new BrotliStream(source, CompressionMode.Decompress),
#if NET11_0_OR_GREATER
            RequestCompression.Zstandard => new ZstandardStream(source, CompressionMode.Decompress),
#endif
            _ => throw new ArgumentOutOfRangeException(nameof(coding)),
        };
        await using var restored = new MemoryStream();
        await decoder.CopyToAsync(restored, cancellationToken);

        await Assert.That(compressed.Headers.ContentEncoding.Single()).IsEqualTo(encodingName);
        await Assert.That(restored.ToArray().SequenceEqual(bytes)).IsTrue();
    }
}
