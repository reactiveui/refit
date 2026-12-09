// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Xml;
using CsCheck;

namespace Refit.Tests;

/// <summary>Checks XML serialization preserves legal text and rejects illegal characters.</summary>
public partial class XmlContentSerializerTests
{
    /// <summary>Verifies legal text and escaping survive a full HTTP content round trip.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task HttpContent_LegalXmlText_PreservesFields(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf('a', 'é', '日', '<', '>', '&', '\'', '"', '\n', '\t').Array[0, 30], Gen.Bool, Gen.Int[0, 60_000])
            .SampleAsync(async (chars, omitName, seconds) =>
            {
                var text = new string(chars);
                var source = new Dto { Name = omitName ? null : text, Identifier = text, CreatedOn = DateTime.UnixEpoch.AddSeconds(seconds) };
                var serializer = new XmlContentSerializer();
                using var content = serializer.ToHttpContent(source);

                var restored = await serializer.FromHttpContentAsync<Dto>(content, cancellationToken);

                await Assert.That((restored?.Name, restored?.Identifier, restored?.CreatedOn)).IsEqualTo((source.Name, source.Identifier, source.CreatedOn));
            });

    /// <summary>Verifies control characters and unmatched surrogates are rejected rather than replaced.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ToHttpContent_IllegalXmlCharacters_RejectsTheBody() =>
        Gen.OneOf(Gen.Char['\u0001', '\u0008'], Gen.OneOf('\uD800', '\uDFFF')).SampleAsync(static async invalid =>
        {
            var source = new Dto { Name = $"a{invalid}b" };
            var serializer = new XmlContentSerializer();
            await Assert.That(() => serializer.ToHttpContent(source)).Throws<InvalidOperationException>();
        });

    /// <summary>Verifies caller settings cannot disable async or the default DTD prohibition.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Settings_ReaderAndWriterFlags_AppliesRequiredOverrides() =>
        Gen.Select(Gen.Bool, Gen.Bool, Gen.Enum<DtdProcessing>(), Gen.Bool).SampleAsync(static async (readerAsync, writerAsync, dtd, indent) =>
        {
            var reader = new XmlReaderSettings { Async = readerAsync, DtdProcessing = dtd };
            var writer = new XmlWriterSettings { Async = writerAsync, Indent = indent };
            var settings = new XmlReaderWriterSettings(reader, writer);

            await Assert.That(settings.ReaderSettings.Async).IsTrue();
            await Assert.That(settings.ReaderSettings.DtdProcessing).IsEqualTo(DtdProcessing.Prohibit);
            await Assert.That(settings.WriterSettings.Async).IsTrue();
            await Assert.That(settings.WriterSettings.Indent).IsEqualTo(indent);
        });
}
