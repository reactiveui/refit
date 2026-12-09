// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks framing and JSON serializer round trips on chunked streams.</summary>
public sealed class SystemTextJsonContentSerializerTests
{
    /// <summary>Gets text that requires JSON escaping and includes multibyte Unicode.</summary>
    private static Gen<string> JsonTextGen { get; } = Gen.OneOf('a', 'é', '日', '\n', '\r', '\t', '"', '\\', '\0').Array[0, 20].Select(static chars => new string(chars));

    /// <summary>Verifies JSON array, JSON Lines and SSE readers reconstruct the same ordered values across arbitrary read boundaries.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task DeserializeStreamAsync_ChunkedFraming_RoundTripsRecords(CancellationToken cancellationToken) =>
        Gen.Select(JsonTextGen.Array[0, 10], Gen.Enum<StreamingContentFormat>(), Gen.Int[1, 11]).SampleAsync(async (names, format, chunk) =>
        {
            var values = names.Select(static (name, index) => new JsonLineRecord { Id = index.ToString(CultureInfo.InvariantCulture), Name = name }).ToArray();
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = format == StreamingContentFormat.ServerSentEvents };
            var serializer = new SystemTextJsonContentSerializer(options);
            var bytes = await EncodeStreamingContentAsync(values, format, serializer, options, cancellationToken);
            await using var stream = new ChunkLimitedJsonStream(bytes, chunk);
            List<(string? Id, string? Name)> actual = [];
            await foreach (var item in serializer.DeserializeStreamAsync<JsonLineRecord>(stream, format, cancellationToken))
            {
                var item2 = await Assert.That(item).IsNotNull();
                actual.Add((item2.Id, item2.Name));
            }

            await Assert.That(actual.SequenceEqual(values.Select(static value => (value.Id, value.Name)))).IsTrue();
        });

    /// <summary>Verifies HTTP content round-trips regardless of the configured JSON naming policy.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task HttpContent_NamingOptions_RoundTripsRecord(CancellationToken cancellationToken) =>
        Gen.Select(JsonTextGen, JsonTextGen, Gen.OneOf(null, JsonNamingPolicy.CamelCase, JsonNamingPolicy.SnakeCaseLower))
            .SampleAsync(async (id, name, naming) =>
            {
                var serializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions { PropertyNamingPolicy = naming });
                var source = new JsonLineRecord { Id = id, Name = name };
                using var content = serializer.ToHttpContent(source);
                var restored = await serializer.FromHttpContentAsync<JsonLineRecord>(content, cancellationToken);

                await Assert.That((restored?.Id, restored?.Name)).IsEqualTo((id, name));
            });

    /// <summary>Writes the independent framing used by each format.</summary>
    /// <param name="items">The records to send.</param>
    /// <param name="format">The format being exercised.</param>
    /// <param name="serializer">The serializer for JSON Lines request content.</param>
    /// <param name="options">The options used by the reference serializer.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>The body bytes.</returns>
    private static async Task<byte[]> EncodeStreamingContentAsync(
        JsonLineRecord[] items,
        StreamingContentFormat format,
        SystemTextJsonContentSerializer serializer,
        JsonSerializerOptions options,
        CancellationToken cancellationToken)
    {
        if (format == StreamingContentFormat.JsonLines)
        {
            using var lines = new JsonLinesContent<JsonLineRecord>(items, serializer);
            var bytes = await lines.ReadAsByteArrayAsync(cancellationToken);
            var text = Encoding.UTF8.GetString(bytes);
            await Assert.That(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(items.Length);
            return bytes;
        }

        if (format == StreamingContentFormat.JsonArray)
        {
            return JsonSerializer.SerializeToUtf8Bytes(items, options);
        }

        var events = items.Select(item => string.Join('\n', JsonSerializer.Serialize(item, options).Split('\n').Select(static line => $"data: {line}")));
        return Encoding.UTF8.GetBytes(string.Concat(events.Select(static text => $"{text}\n\n")));
    }

    /// <summary>A stream that allows a UTF-8 code point or framing marker to span reads.</summary>
    /// <param name="bytes">The input.</param>
    /// <param name="maxChunk">The maximum bytes to return per read.</param>
    private sealed class ChunkLimitedJsonStream(byte[] bytes, int maxChunk) : MemoryStream(bytes, false)
    {
        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, maxChunk)], cancellationToken);
    }
}
