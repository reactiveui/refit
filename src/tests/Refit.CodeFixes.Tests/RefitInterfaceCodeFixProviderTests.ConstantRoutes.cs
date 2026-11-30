// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Refit.CodeFixes.Tests;

/// <content>Properties for routes supplied as constant expressions.</content>
public sealed partial class RefitInterfaceCodeFixProviderTests
{
    /// <summary>Checks that fixing a constant route does not modify the shared constant or other uses.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task ApplyFix_ConstantExpression_RewritesOnlyTheRouteArgument(CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf('a', 'Z', '-', '0', '\\', '/').Array[1, 12], Gen.Bool).SampleAsync(
            async (characters, concatenate) =>
            {
                var suffix = new string(characters);
                var route = $"/resource\\{suffix}";
                var routeLiteral = SymbolDisplay.FormatLiteral(route, quote: true);
                var expression = concatenate ? $"Routes.Prefix + @\"{suffix}\"" : "Routes.Complete";
                var source = $$"""
                    using Refit;
                    using System.Threading.Tasks;
                    internal static class Routes
                    {
                        internal const string Prefix = "/resource\\";
                        internal const string Complete = {{routeLiteral}};
                    }
                    public interface IApi
                    {
                        [Get(path: /* route */ {{expression}} )] Task<string> Get();
                    }
                    """;
                var corrected = SymbolDisplay.FormatLiteral(route.Replace('\\', '/'), quote: true);
                var expected = source.Replace(expression, corrected, StringComparison.Ordinal);
                using var workspace = new AdhocWorkspace();
                var document = CodeFixFixture.AddLibrary(workspace, "ConstantRoute")
                    .AddDocument("Api.cs", SourceText.From(source));
                var provider = CodeFixFixture.GetCodeFixProvider();
                var action = await GetAction(document, provider, RouteRule, cancellationToken);
                await Assert.That(action).IsNotNull();
                var solution = await ApplyAction(document.Project.Solution, action, cancellationToken);
                var fixedDocument = RequireDocument(solution, document.Id);
                await AssertDocument(fixedDocument, expected, RouteRule, 0, 0, cancellationToken);
                await Assert.That(await GetAction(fixedDocument, provider, RouteRule, cancellationToken)).IsNull();
            },
            iter: 12,
            threads: 1);
}
