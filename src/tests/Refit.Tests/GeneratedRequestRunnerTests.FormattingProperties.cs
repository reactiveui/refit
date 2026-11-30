// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <content>Properties for generated request formatting and options.</content>
public partial class GeneratedRequestRunnerTests
{
    /// <summary>Checks that a registered formatter only changes values of its exact runtime type.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task FormatUrlParameter_TypeOverride_LeavesOtherValuesToTheDefault() =>
        Gen.Select(Gen.OneOf('a', 'Z', 'é', '/', ' ').Array[0, 12], Gen.Int).SampleAsync(static async (characters, number) =>
        {
            var settings = new RefitSettings();
            var text = new string(characters);
            var provider = GeneratedParameterAttributeProvider.Empty;
            await Assert.That(GeneratedRequestRunner.FormatUrlParameter(settings, text, provider, typeof(string))).IsEqualTo(text);

            settings.UrlParameterFormatterMap.Add(typeof(string), new NullUrlParameterFormatter());
            await Assert.That(GeneratedRequestRunner.FormatUrlParameter(settings, text, provider, typeof(object))).IsNull();
            await Assert.That(GeneratedRequestRunner.FormatUrlParameter(settings, number, provider, typeof(int)))
                .IsEqualTo(number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await Assert.That(GeneratedRequestRunner.FormatUrlParameter(settings, null, provider, typeof(string))).IsNull();
        });

    /// <summary>Checks that an explicit timeout round-trips without setting a timeout on any other request.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task SetRequestTimeout_ExplicitMilliseconds_OnlyChangesTheRequestOption() =>
        Gen.Int[1, int.MaxValue].SampleAsync(static async milliseconds =>
        {
            using var configured = new HttpRequestMessage();
            using var unconfigured = new HttpRequestMessage();
            GeneratedRequestRunner.SetRequestTimeout(configured, milliseconds);

            await Assert.That(GeneratedRequestRunner.GetRequestTimeout(configured)).IsEqualTo(milliseconds);
            await Assert.That(GeneratedRequestRunner.GetRequestTimeout(unconfigured)).IsEqualTo(0);
        });

    /// <summary>Checks that multipart content keeps the serialized value or reports the failing field and inner error.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task SerializeMultipartPart_DelegatesToTheConfiguredSerializer(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf('a', 'Z', '-').Array[1, 12], Gen.OneOf('a', 'é', ' ').Array[0, 12]).SampleAsync(
            async (fieldCharacters, valueCharacters) =>
            {
                var field = new string(fieldCharacters);
                var value = new string(valueCharacters);
                using var content = GeneratedRequestRunner.SerializeMultipartPart(CreateSettings(), value, field);
                await Assert.That(await content.ReadAsStringAsync(cancellationToken)).IsEqualTo($"serialized:{value}");

                var failure = new NotSupportedException(value);
                var settings = CreateSettings(new RecordingContentSerializer { SerializeException = failure });
                var error = await Assert.That(() => GeneratedRequestRunner.SerializeMultipartPart(settings, value, field))
                    .ThrowsExactly<ArgumentException>();
                await Assert.That(error?.InnerException).IsSameReferenceAs(failure);
                await Assert.That(error?.Message).Contains($"Parameter {field} is of type String");
            });
}
