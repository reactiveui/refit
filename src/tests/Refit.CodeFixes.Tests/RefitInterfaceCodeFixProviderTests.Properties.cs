// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Refit.Analyzers;

namespace Refit.CodeFixes.Tests;

/// <content>Properties for registered fixes and their batch scopes.</content>
public sealed partial class RefitInterfaceCodeFixProviderTests
{
    /// <summary>The diagnostic for a route containing backslashes.</summary>
    private const string RouteRule = "RF003";

    /// <summary>The diagnostic for an unsupported header collection.</summary>
    private const string HeadersRule = "RF005";

    /// <summary>Unsupported types used as header collections in the generated declarations.</summary>
    private enum InvalidHeaderType
    {
        /// <summary>An array of strings.</summary>
        Array = 0,

        /// <summary>A concrete dictionary rather than the interface.</summary>
        Dictionary = 1,

        /// <summary>An object.</summary>
        Object = 2,
    }

    /// <summary>Checks that each registered fix removes just its diagnostic and has no second edit.</summary>
    /// <param name="rule">The diagnostic to fix.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(RouteRule)]
    [Arguments(HeadersRule)]
    public Task ApplyFix_RandomDeclaration_OnlyChangesTheTarget(string rule, CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf('a', 'Z', '-', '0', '\\', '/', ' ').Array[1, 12], Gen.Enum<InvalidHeaderType>()).SampleAsync(
            async (characters, headerType) =>
            {
                using var workspace = new AdhocWorkspace();
                var project = CodeFixFixture.AddLibrary(workspace, "FixProject");
                var (source, expected) = InterfaceSource("SingleDocument", characters, headerType, rule, 1);
                var document = project.AddDocument("SingleDocument.cs", SourceText.From(source));
                var provider = CodeFixFixture.GetCodeFixProvider();
                var action = await GetAction(document, provider, rule, cancellationToken);
                await Assert.That(action).IsNotNull();
                var fixedSolution = await ApplyAction(document.Project.Solution, action, cancellationToken);
                var fixedDocument = RequireDocument(fixedSolution, document.Id);
                await AssertDocument(fixedDocument, expected, rule, 0, 1, cancellationToken);

                var secondAction = await GetAction(fixedDocument, provider, rule, cancellationToken);
                await Assert.That(secondAction).IsNull();
            },
            iter: 12,
            threads: 1);

    /// <summary>Checks both fixes at every supported batch scope, including a second application.</summary>
    /// <param name="rule">The diagnostic to fix.</param>
    /// <param name="scope">The scope to fix.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(RouteRule, FixAllScope.Document)]
    [Arguments(RouteRule, FixAllScope.Project)]
    [Arguments(RouteRule, FixAllScope.Solution)]
    [Arguments(HeadersRule, FixAllScope.Document)]
    [Arguments(HeadersRule, FixAllScope.Project)]
    [Arguments(HeadersRule, FixAllScope.Solution)]
    public Task FixAll_RandomDeclarations_PreservesDocumentsOutsideScope(string rule, FixAllScope scope, CancellationToken cancellationToken) =>
        Gen.Select(Gen.OneOf('a', 'Z', '-', '0', '\\', '/', ' ').Array[1, 12], Gen.Enum<InvalidHeaderType>(), Gen.Int[2, 4]).SampleAsync(
            (characters, headerType, methodCount) => AssertFixAll(rule, scope, characters, headerType, methodCount, cancellationToken),
            iter: 6,
            threads: 1);

    /// <summary>Checks a scope against several documents with more than one diagnostic each.</summary>
    /// <param name="rule">The diagnostic to fix.</param>
    /// <param name="scope">The scope to fix.</param>
    /// <param name="characters">The variable route text.</param>
    /// <param name="headerType">The unsupported header collection type.</param>
    /// <param name="methodCount">The number of methods per document.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the assertions.</returns>
    /// <exception cref="InvalidOperationException">The provider has no action for the diagnostic.</exception>
    private static async Task AssertFixAll(
        string rule,
        FixAllScope scope,
        char[] characters,
        InvalidHeaderType headerType,
        int methodCount,
        CancellationToken cancellationToken)
    {
        using var workspace = new AdhocWorkspace();
        var project = CodeFixFixture.AddLibrary(workspace, "First");
        var otherProject = CodeFixFixture.AddLibrary(workspace, "Second");
        var solution = otherProject.Solution;
        (ProjectId Project, string Name, bool InScope)[] positions =
        [
            (project.Id, "Selected", true),
            (project.Id, "Sibling", scope != FixAllScope.Document),
            (otherProject.Id, "Other", scope == FixAllScope.Solution)
        ];
        var documents = new List<(DocumentId Id, string Expected, int Remaining)>();
        foreach (var (projectId, name, inScope) in positions)
        {
            var (source, fixedSource) = InterfaceSource(name, characters, headerType, rule, methodCount);
            var id = DocumentId.CreateNewId(projectId);
            solution = solution.AddDocument(id, $"{name}.cs", SourceText.From(source));
            documents.Add((id, inScope ? fixedSource : source, inScope ? 0 : methodCount));
        }

        var origin = RequireDocument(solution, documents[0].Id);
        var provider = CodeFixFixture.GetCodeFixProvider();
        var key = (await GetAction(origin, provider, rule, cancellationToken))?.EquivalenceKey
            ?? throw new InvalidOperationException($"No registered code fix with an equivalence key for {rule}.");
        var fixedSolution = await ApplyFixAll(origin, provider, scope, key, rule, cancellationToken);
        var repeatedSolution = await ApplyFixAll(RequireDocument(fixedSolution, origin.Id), provider, scope, key, rule, cancellationToken);

        foreach (var (id, expected, remaining) in documents)
        {
            var document = RequireDocument(fixedSolution, id);
            await AssertDocument(document, expected, rule, remaining, methodCount, cancellationToken);
            await Assert.That((await RequireDocument(repeatedSolution, id).GetTextAsync(cancellationToken)).ToString())
                .IsEqualTo(expected);
        }
    }

    /// <summary>Builds the original and expected text, with both kinds of diagnostics in each method.</summary>
    /// <param name="name">A unique namespace suffix for the document.</param>
    /// <param name="characters">The variable route text.</param>
    /// <param name="headerType">The unsupported header type.</param>
    /// <param name="rule">The rule whose target text is replaced.</param>
    /// <param name="methodCount">The number of methods.</param>
    /// <returns>The full original and fixed source.</returns>
    private static (string Original, string Fixed) InterfaceSource(
        string name,
        char[] characters,
        InvalidHeaderType headerType,
        string rule,
        int methodCount)
    {
        var type = headerType switch
        {
            InvalidHeaderType.Array => "string[]",
            InvalidHeaderType.Dictionary => "Dictionary<string, string>",
            _ => "object"
        };
        var prefix = $$"""
            using Refit;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            namespace {{name}};
            public interface IApi
            {
            """;
        var original = new List<string> { prefix };
        var expected = new List<string> { prefix };
        for (var index = 0; index < methodCount; index++)
        {
            var route = $"/{name}{index}\\{new string(characters)}";
            var verbatim = $"@\"{route}\"";
            var correctedRoute = SymbolDisplay.FormatLiteral(route.Replace('\\', '/'), quote: true);
            original.Add(Method(index, verbatim, type));
            expected.Add(Method(
                index,
                rule == RouteRule ? correctedRoute : verbatim,
                rule == HeadersRule ? "global::System.Collections.Generic.IDictionary<string, string>" : type));
        }

        const string suffix = "}\n\n// This spacing belongs to unrelated code.\ninternal sealed class  Unrelated  { }\n";
        original.Add(suffix);
        expected.Add(suffix);
        return (string.Join("\n", original), string.Join("\n", expected));
    }

    /// <summary>Renders a method with significant trivia around both edited nodes.</summary>
    /// <param name="index">The method index.</param>
    /// <param name="route">The route literal.</param>
    /// <param name="type">The header collection type.</param>
    /// <returns>The method declaration.</returns>
    private static string Method(int index, string route, string type) =>
        $"    [Get( /* route */ {route} )] Task<string> M{index}([HeaderCollection] /* headers */ {type}  headers);";

    /// <summary>Compares the entire source text and checks that it still compiles and reports exactly the expected diagnostics.</summary>
    /// <param name="document">The document to check.</param>
    /// <param name="expected">The expected text.</param>
    /// <param name="rule">The diagnostic targeted by the fix.</param>
    /// <param name="remaining">The number of remaining targeted diagnostics.</param>
    /// <param name="unrelated">The number of diagnostics of the other fixable type.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the assertions.</returns>
    /// <exception cref="InvalidOperationException">The project has no compilation.</exception>
    private static async Task AssertDocument(
        Document document,
        string expected,
        string rule,
        int remaining,
        int unrelated,
        CancellationToken cancellationToken)
    {
        await Assert.That((await document.GetTextAsync(cancellationToken)).ToString()).IsEqualTo(expected);
        var compilation = await document.Project.GetCompilationAsync(cancellationToken)
            ?? throw new InvalidOperationException("The test project has no compilation.");
        var errors = compilation.GetDiagnostics(cancellationToken).Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        await Assert.That(string.Join("\n", errors)).IsEqualTo(string.Empty);

        // A remaining invalid route or header can also report a reflection fallback warning.
        var diagnostics = (await GetDocumentDiagnostics(document, cancellationToken))
            .Where(static diagnostic => diagnostic.Id != "RF006").ToArray();
        await Assert.That(diagnostics.Length).IsEqualTo(remaining + unrelated);
        await Assert.That(diagnostics.Count(diagnostic => diagnostic.Id == rule)).IsEqualTo(remaining);
        await Assert.That(diagnostics.Count(diagnostic => diagnostic.Id == (rule == RouteRule ? HeadersRule : RouteRule))).IsEqualTo(unrelated);
    }

    /// <summary>Finds the provider's action for the first matching analyzer diagnostic in a document.</summary>
    /// <param name="document">The document to analyze.</param>
    /// <param name="provider">The provider to query.</param>
    /// <param name="rule">The diagnostic ID.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>The registered action, or null when there is no matching diagnostic.</returns>
    private static async Task<CodeAction?> GetAction(Document document, CodeFixProvider provider, string rule, CancellationToken cancellationToken)
    {
        var diagnostics = await GetDocumentDiagnostics(document, cancellationToken);
        var diagnostic = Array.Find(diagnostics, diagnostic => diagnostic.Id == rule);
        if (diagnostic is null)
        {
            return null;
        }

        var actions = new List<CodeAction>();
        await provider.RegisterCodeFixesAsync(new(document, diagnostic, (action, _) => actions.Add(action), cancellationToken));
        return actions.Single();
    }

    /// <summary>Applies the provider's batch action if a fix is available within the chosen scope.</summary>
    /// <param name="document">The originating document.</param>
    /// <param name="provider">The code-fix provider.</param>
    /// <param name="scope">The scope to fix.</param>
    /// <param name="key">The registered action's equivalence key.</param>
    /// <param name="rule">The diagnostic ID.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>The resulting solution.</returns>
    /// <exception cref="InvalidOperationException">The provider does not support Fix All.</exception>
    private static async Task<Solution> ApplyFixAll(
        Document document,
        CodeFixProvider provider,
        FixAllScope scope,
        string key,
        string rule,
        CancellationToken cancellationToken)
    {
        var context = new FixAllContext(document, provider, scope, key, [rule], new RefitDiagnosticProvider(rule), cancellationToken);
        var fixAll = provider.GetFixAllProvider() ?? throw new InvalidOperationException("The provider did not supply a Fix All action.");
        return await ApplyAction(document.Project.Solution, await fixAll.GetFixAsync(context), cancellationToken);
    }

    /// <summary>Reads the solution returned by the action, or retains the original solution when there is no action.</summary>
    /// <param name="original">The original solution.</param>
    /// <param name="action">The action, if any.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>The resulting solution.</returns>
    private static async Task<Solution> ApplyAction(Solution original, CodeAction? action, CancellationToken cancellationToken) =>
        action is null
            ? original
            : (await action.GetOperationsAsync(cancellationToken)).OfType<ApplyChangesOperation>().Single().ChangedSolution;

    /// <summary>Fetches a document that must be present in the solution.</summary>
    /// <param name="solution">The solution snapshot.</param>
    /// <param name="id">The document ID.</param>
    /// <returns>The document.</returns>
    /// <exception cref="InvalidOperationException">The solution does not contain the document.</exception>
    private static Document RequireDocument(Solution solution, DocumentId id) =>
        solution.GetDocument(id) ?? throw new InvalidOperationException($"Solution did not preserve {id}.");

    /// <summary>Runs the real analyzer and returns only diagnostics on the requested syntax tree.</summary>
    /// <param name="document">The document to analyze.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>Diagnostics reported for the document.</returns>
    private static async Task<Diagnostic[]> GetDocumentDiagnostics(Document document, CancellationToken cancellationToken)
    {
        var tree = await document.GetSyntaxTreeAsync(cancellationToken);
        return (await GetProjectDiagnostics(document.Project, cancellationToken)).Where(diagnostic => diagnostic.Location.SourceTree == tree).ToArray();
    }

    /// <summary>Runs the real analyzer in a project.</summary>
    /// <param name="project">The project to analyze.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>Diagnostics reported by the analyzer.</returns>
    /// <exception cref="InvalidOperationException">The project has no compilation.</exception>
    private static async Task<IEnumerable<Diagnostic>> GetProjectDiagnostics(Project project, CancellationToken cancellationToken)
    {
        var compilation = await project.GetCompilationAsync(cancellationToken)
            ?? throw new InvalidOperationException("The test project has no compilation.");
        return await compilation.WithAnalyzers([new RefitInterfaceAnalyzer()]).GetAnalyzerDiagnosticsAsync(cancellationToken);
    }

    /// <summary>Supplies the requested diagnostic from the current solution snapshot to Roslyn's batch fixer.</summary>
    /// <param name="rule">The diagnostic ID being fixed.</param>
    private sealed class RefitDiagnosticProvider(string rule) : FixAllContext.DiagnosticProvider
    {
        /// <inheritdoc/>
        public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
            (await GetDocumentDiagnostics(document, cancellationToken)).Where(diagnostic => diagnostic.Id == rule);

        /// <inheritdoc/>
        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>([]);

        /// <inheritdoc/>
        public override async Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            (await GetProjectDiagnostics(project, cancellationToken)).Where(diagnostic => diagnostic.Id == rule);
    }
}
