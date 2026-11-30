// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace Refit.CodeFixes.Tests;

/// <summary>Tests for Refit interface code fixes.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed partial class RefitInterfaceCodeFixProviderTests
{
    /// <summary>Verifies the provider supports Roslyn's batch fix-all provider.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFixAllProviderReturnsBatchFixer() =>
        await Assert.That(CodeFixFixture.GetFixAllProvider()).IsNotNull();

    /// <summary>Verifies RF003 replaces backslashes in route literals.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RouteBackslashFixUsesForwardSlashes()
    {
        var fixedSource = await CodeFixFixture.ApplyFirstFix(
            """
            using System.Threading.Tasks;
            using Refit;

            namespace RefitCodeFixTest;

            public interface IGeneratedClient
            {
                [Get("/bad\\route")]
                Task<string> BadRoute();
            }
            """,
            "RF003");

        await Assert.That(fixedSource).Contains("[Get(\"/bad/route\")]");
    }

    /// <summary>Verifies RF003 leaves routes unchanged when no backslash is present.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RouteBackslashFixLeavesForwardSlashRoutesUnchanged(CancellationToken cancellationToken)
    {
        const string Source =
            """
            using System.Threading.Tasks;
            using Refit;

            namespace RefitCodeFixTest;

            public interface IGeneratedClient
            {
                [Get("/good/route")]
                Task<string> GoodRoute();
            }
            """;

        var fixedSource = await CodeFixFixture.UseForwardSlashesDirectly(Source, "Get", cancellationToken);

        await Assert.That(fixedSource).IsEqualTo(Source);
    }

    /// <summary>Verifies RF003 leaves source unchanged when the attribute has no string literal to rewrite.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RouteBackslashFixLeavesAttributesWithoutStringLiteralUnchanged(CancellationToken cancellationToken)
    {
        const string Source =
            """
            using System;

            namespace RefitCodeFixTest;

            [Obsolete]
            public interface IGeneratedClient
            {
            }
            """;

        var fixedSource = await CodeFixFixture.UseForwardSlashesDirectly(Source, "Obsolete", cancellationToken);

        await Assert.That(fixedSource).IsEqualTo(Source);
    }

    /// <summary>Verifies a stale RF003 diagnostic does not edit a method whose route attribute was removed.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RouteBackslashFixLeavesNonAttributeSpansUnchanged(CancellationToken cancellationToken)
    {
        const string Source =
            """
            using System.Threading.Tasks;

            public interface IGeneratedClient
            {
                Task<string> GetRoute();
            }
            """;

        var fixedSource = await CodeFixFixture.UseForwardSlashesDirectly(Source, "GetRoute", cancellationToken);

        await Assert.That(fixedSource).IsEqualTo(Source);
    }

    /// <summary>Verifies a stale RF003 diagnostic does not rewrite a route attribute that Roslyn cannot bind.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RouteBackslashFixLeavesUnboundAttributesUnchanged(CancellationToken cancellationToken)
    {
        const string Source =
            """
            using System.Threading.Tasks;

            public interface IGeneratedClient
            {
                [Get("/bad\\route")]
                Task<string> GetRoute();
            }
            """;

        var fixedSource = await CodeFixFixture.UseForwardSlashesDirectly(Source, "Get", cancellationToken);

        await Assert.That(fixedSource).IsEqualTo(Source);
    }

    /// <summary>Verifies RF005 changes HeaderCollection parameters to the supported dictionary type.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HeaderCollectionFixUsesSupportedDictionaryType()
    {
        var fixedSource = await CodeFixFixture.ApplyFirstFix(
            """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Refit;

            namespace RefitCodeFixTest;

            public interface IGeneratedClient
            {
                [Get("/headers")]
                Task<string> Headers([HeaderCollection] IReadOnlyDictionary<string, string> headers);
            }
            """,
            "RF005");

        await Assert.That(fixedSource)
            .Contains("global::System.Collections.Generic.IDictionary<string, string> headers");
    }

    /// <summary>Verifies RF005 leaves source unchanged when the diagnostic span is not a parameter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HeaderCollectionFixLeavesNonParameterSpansUnchanged()
    {
        const string Source =
            """
            namespace RefitCodeFixTest;

            public sealed class NotAParameter
            {
            }
            """;

        var fixedSource = await CodeFixFixture.UseHeaderCollectionTypeDirectly(Source, "NotAParameter");

        await Assert.That(fixedSource).IsEqualTo(Source);
    }
}
