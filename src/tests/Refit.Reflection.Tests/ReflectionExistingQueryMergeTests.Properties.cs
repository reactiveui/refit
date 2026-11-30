// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Reflection.Tests;

/// <summary>Checks the ordering and escaping of query values added to supplied URLs.</summary>
public sealed partial class ReflectionExistingQueryMergeTests
{
    /// <summary>Requests a legacy route with an explicitly empty query key.</summary>
    internal interface IEmptyQueryAliasApi
    {
        /// <summary>Gets items with a nameless query value.</summary>
        /// <param name="value">The value to escape.</param>
        /// <returns>The response text.</returns>
        [Get("/items")]
        Task<string> Get([AliasAs("")] string value);
    }

    /// <summary>Gets text with spaces, non-ASCII characters and URI delimiters.</summary>
    private static Gen<string> UrlValueGen { get; } = Gen.OneOf('a', 'é', '日', ' ', '#', '&', '=', '/', '+', '%')
        .Array[0, 12].Select(static letters => new string(letters));

    /// <summary>Verifies appended values appear after the existing query and before the fragment.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task RelativeOrAbsoluteUrl_WithFragment_AppendsQueryBeforeFragment() =>
        Gen.Select(Gen.OneOf("callback", "https://example.test/callback"), Gen.Bool, UrlValueGen, UrlValueGen)
            .SampleAsync(static async (prefix, hasQuery, value, fragmentValue) =>
            {
                var path = hasQuery ? $"{prefix}?existing=1" : prefix;
                var fragment = $"#section{Uri.EscapeDataString(fragmentValue)}";
                using var request = new HttpRequestMessage();

                RequestBuilderImplementation.AssignRelativeOrAbsoluteRequestUri(request, path + fragment, [new("filter", value)]);

                var separator = hasQuery ? '&' : '?';
                await Assert.That(request.RequestUri!.OriginalString).IsEqualTo($"{path}{separator}filter={Uri.EscapeDataString(value)}{fragment}");
            });

    /// <summary>Verifies that pre-existing values merge in first-seen order before the appended value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task AbsoluteUrl_WithDuplicateKeys_MergesBeforeAppendedValue() =>
        Gen.Select(Gen.OneOf("http", "https"), UrlValueGen, UrlValueGen, UrlValueGen)
            .SampleAsync(static (scheme, first, second, third) =>
            {
                var path = $"{scheme}://example.test/search";
                var url = $"{path}?Name={Uri.EscapeDataString(first)}&Other={Uri.EscapeDataString(second)}&name={Uri.EscapeDataString(third)}";
                var expected = $"{path}?Name={Uri.EscapeDataString($"{first},{third}")}&Other={Uri.EscapeDataString(second)}&token=abc";

                return AssertMergeAsync(url, expected);
            });

    /// <summary>Checks that an empty query key still starts a query rather than extending the path.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task LegacyRoute_EmptyQueryAlias_PreservesTheQueryBoundary() =>
        UrlValueGen.SampleAsync(static async value =>
        {
            var factory = new RequestBuilderImplementation<IEmptyQueryAliasApi>()
                .BuildRequestFactoryForMethod(nameof(IEmptyQueryAliasApi.Get));
            using var request = await factory([value]);
            await Assert.That(request.RequestUri!.OriginalString).IsEqualTo($"http://api/items?={Uri.EscapeDataString(value)}");
        });
}
