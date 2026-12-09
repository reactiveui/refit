// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Verifies <c>RestService.For&lt;T&gt;(HttpClient, RefitSettings?)</c> falls back to the type-keyed
/// generated settings factory when the strongly typed holder for the interface is unset.</summary>
public sealed class RestServiceGeneratedFactoryFallbackTests
{
    /// <summary>Verifies the type-keyed settings factory is used when the generic holder is null.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForUsesTypeKeyedSettingsFactoryWhenGenericHolderIsUnset()
    {
        var stub = new RestServiceFallbackApiStub();
        RestService.RegisterGeneratedSettingsFactory<IRestServiceFallbackApi>((_, _) => stub);

        // Clear only the strongly typed holder so For<T> falls through to the type-keyed dictionary registered above.
        RestService.GeneratedSettingsFactory<IRestServiceFallbackApi>.Factory = null;

        using var client = HttpClientTestFactory.Create(new Uri("http://api/"));
        var api = RestService.ForGenerated<IRestServiceFallbackApi>(client, new());

        await Assert.That(api).IsSameReferenceAs(stub);

        // The same fallback path defaults the settings when none are supplied.
        var apiWithDefaultSettings = RestService.ForGenerated<IRestServiceFallbackApi>(client);

        await Assert.That(apiWithDefaultSettings).IsSameReferenceAs(stub);
    }

    /// <summary>Verifies a registered factory that returns null fails with the interface named, for both factory shapes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TypeKeyedFactoriesThatReturnNull_ThrowNamingTheInterface()
    {
        RestService.RegisterGeneratedSettingsFactory(static (_, _) => NullArgument.Of<INullSettingsFactoryApi>());
        RestService.RegisterGeneratedFactory(static (_, _) => NullArgument.Of<INullRequestBuilderFactoryApi>());

        // Clear the strongly typed holders so the type-keyed wrappers, which check the result, are used.
        RestService.GeneratedSettingsFactory<INullSettingsFactoryApi>.Factory = null;
        RestService.GeneratedFactory<INullRequestBuilderFactoryApi>.Factory = null;

        using var client = HttpClientTestFactory.Create(new Uri("http://api/"));

        await Assert.That(() => RestService.ForGenerated<INullSettingsFactoryApi>(client, new()))
            .Throws<InvalidOperationException>()
            .WithMessageContaining(nameof(INullSettingsFactoryApi));
        await Assert.That(() => RestService.For<INullRequestBuilderFactoryApi>(client, new RefitSettings()))
            .Throws<InvalidOperationException>()
            .WithMessageContaining(nameof(INullRequestBuilderFactoryApi));
    }
}
