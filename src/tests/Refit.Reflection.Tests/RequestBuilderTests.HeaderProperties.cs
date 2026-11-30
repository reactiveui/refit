// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks that the reflection request builder sanitizes both sides of a header.</summary>
public partial class RequestBuilderTests
{
    /// <summary>Verifies header collection entries cannot preserve carriage returns or line feeds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task AddHeadersToRequest_LineBreaks_AreRemovedFromNamesAndValues() =>
        Gen.Select(Gen.OneOf('a', 'z', '\r', '\n').Array[0, 8], Gen.OneOf('v', ' ', '\r', '\n').Array[1, 12]).SampleAsync(static async (name, value) =>
        {
            var rawName = $"X-{new string(name)}";
            var rawValue = $"prefix{new string(value)}suffix";
            var expectedName = string.Concat(rawName.Where(static c => c is not ('\r' or '\n')));
            var expectedValue = string.Concat(rawValue.Where(static c => c is not ('\r' or '\n')));
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/");

            RequestBuilderImplementation.AddHeadersToRequest(new() { [rawName] = rawValue }, request, false);

            await Assert.That(request.Headers.GetValues(expectedName).Single()).IsEqualTo(expectedValue);
            await Assert.That(request.Headers.Single().Key).IsEqualTo(expectedName);
        });
}
