// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Operations;
using Refit.Analyzers;

namespace Refit.CodeFixes;

/// <summary>Provides safe code fixes for Refit interface analyzer diagnostics.</summary>
[System.Diagnostics.DebuggerDisplay("{FixableDiagnosticIds}")]
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RefitInterfaceCodeFixProvider))]
public sealed class RefitInterfaceCodeFixProvider : CodeFixProvider
{
    /// <summary>The title for the route slash code fix.</summary>
    private const string UseForwardSlashesTitle = "Use forward slashes in Refit route";

    /// <summary>The title for the header collection code fix.</summary>
    private const string UseHeaderCollectionTypeTitle =
        "Use IDictionary<string, string> for HeaderCollection";

    /// <inheritdoc/>
    public override ImmutableArray<string> FixableDiagnosticIds { get; } =
        CreateFixableDiagnosticIds();

    /// <inheritdoc/>
    public override FixAllProvider GetFixAllProvider() =>
        WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            switch (diagnostic.Id)
            {
                case DiagnosticIds.InvalidRouteBackslash:
                {
                    context.RegisterCodeFix(
                        CodeAction.Create(
                            UseForwardSlashesTitle,
                            cancellationToken => UseForwardSlashesAsync(
                                context.Document,
                                diagnostic,
                                cancellationToken),
                            UseForwardSlashesTitle),
                        diagnostic);
                    break;
                }

                case DiagnosticIds.InvalidHeaderCollectionParameter:
                {
                    context.RegisterCodeFix(
                        CodeAction.Create(
                            UseHeaderCollectionTypeTitle,
                            cancellationToken => UseHeaderCollectionTypeAsync(
                                context.Document,
                                diagnostic,
                                cancellationToken),
                            UseHeaderCollectionTypeTitle),
                        diagnostic);
                    break;
                }
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Replaces backslashes in a constant Refit route with forward slashes.</summary>
    /// <param name="document">The document to update.</param>
    /// <param name="diagnostic">The diagnostic to fix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated document.</returns>
    internal static async Task<Document> UseForwardSlashesAsync(
        Document document,
        Diagnostic diagnostic,
        CancellationToken cancellationToken)
    {
        var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;

        var attribute = root
            .FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
            .FirstAncestorOrSelf<AttributeSyntax>();
        if (attribute is null)
        {
            return document;
        }

        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (semanticModel?.GetOperation(attribute, cancellationToken) is not IAttributeOperation { Operation: IObjectCreationOperation creation })
        {
            return document;
        }

        foreach (var argument in creation.Arguments)
        {
            if (argument.Parameter?.Ordinal != 0
                || argument.Syntax is not AttributeArgumentSyntax { Expression: var expression }
                || argument.Value.ConstantValue.Value is not string route
                || route.IndexOf('\\') < 0)
            {
                continue;
            }

            // Replace only the route argument. A named constant can also be used by other requests.
            var updatedLiteral = SyntaxFactory
                .LiteralExpression(
                    SyntaxKind.StringLiteralExpression,
                    SyntaxFactory.Literal(route.Replace('\\', '/')))
                .WithTriviaFrom(expression);
            return document.WithSyntaxRoot(root.ReplaceNode(expression, updatedLiteral));
        }

        return document;
    }

    /// <summary>Changes an invalid HeaderCollection parameter type to the supported dictionary type.</summary>
    /// <param name="document">The document to update.</param>
    /// <param name="diagnostic">The diagnostic to fix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated document.</returns>
    internal static async Task<Document> UseHeaderCollectionTypeAsync(
        Document document,
        Diagnostic diagnostic,
        CancellationToken cancellationToken)
    {
        var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;

        var parameter = root
            .FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
            .FirstAncestorOrSelf<ParameterSyntax>();
        if (parameter?.Type is null)
        {
            return document;
        }

        var replacementType = SyntaxFactory.ParseTypeName(
            "global::System.Collections.Generic.IDictionary<string, string>");
        var updatedParameter = parameter.WithType(replacementType.WithTriviaFrom(parameter.Type));
        return document.WithSyntaxRoot(root.ReplaceNode(parameter, updatedParameter));
    }

    /// <summary>
    /// Creates the immutable fixable ID set. A collection expression cannot be used: the code fix
    /// compiles against System.Collections.Immutable 7.0.0, which predates [CollectionBuilder] on
    /// <see cref="ImmutableArray{T}"/>.
    /// </summary>
    /// <returns>The fixable diagnostic IDs.</returns>
    private static ImmutableArray<string> CreateFixableDiagnosticIds()
    {
        const int fixableDiagnosticCount = 2;
        var builder = ImmutableArray.CreateBuilder<string>(fixableDiagnosticCount);
        builder.Add(DiagnosticIds.InvalidRouteBackslash);
        builder.Add(DiagnosticIds.InvalidHeaderCollectionParameter);
        return builder.MoveToImmutable();
    }
}
