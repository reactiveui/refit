// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Tests for the per-semantic-model memo of whole-tree scans.</summary>
public sealed class SyntaxTreeScanMemoTests
{
    /// <summary>A tree with one method and one interface to remember.</summary>
    private const string Source = "public interface IApi : System.IDisposable { void Run(); }";

    /// <summary>Verifies one semantic model always maps to the same memo.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForReturnsSameMemoPerModel(CancellationToken cancellationToken)
    {
        var (model, _, _) = await CreateModelAsync(cancellationToken);

        await Assert.That(SyntaxTreeScanMemo.For(model)).IsSameReferenceAs(SyntaxTreeScanMemo.For(model));
    }

    /// <summary>Verifies two semantic models over the same tree do not share remembered results.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ForSecondModelReturnsDistinctMemo(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(Source, cancellationToken: cancellationToken);
        var firstModel = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var secondModel = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var method = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        SyntaxTreeScanMemo.For(firstModel).SetFirstRefitMethod(method);

        var secondMemo = SyntaxTreeScanMemo.For(secondModel);

        await Assert.That(secondMemo).IsNotSameReferenceAs(SyntaxTreeScanMemo.For(firstModel));
        await Assert.That(secondMemo.TryGetFirstRefitMethod(out _)).IsFalse();
    }

    /// <summary>Verifies a fresh memo reports that the first Refit method scan has not run.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FirstRefitMethodStartsUncomputed(CancellationToken cancellationToken)
    {
        var (model, _, _) = await CreateModelAsync(cancellationToken);

        var computed = SyntaxTreeScanMemo.For(model).TryGetFirstRefitMethod(out var method);

        await Assert.That(computed).IsFalse();
        await Assert.That(method).IsNull();
    }

    /// <summary>Verifies a remembered Refit method is returned.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FirstRefitMethodIsRemembered(CancellationToken cancellationToken)
    {
        var (model, method, _) = await CreateModelAsync(cancellationToken);
        var memo = SyntaxTreeScanMemo.For(model);
        memo.SetFirstRefitMethod(method);

        var computed = memo.TryGetFirstRefitMethod(out var remembered);

        await Assert.That(computed).IsTrue();
        await Assert.That(remembered).IsSameReferenceAs(method);
    }

    /// <summary>Verifies a scan that found nothing is remembered as computed, so it is not repeated.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FirstRefitMethodRemembersNull(CancellationToken cancellationToken)
    {
        var (model, _, _) = await CreateModelAsync(cancellationToken);
        var memo = SyntaxTreeScanMemo.For(model);
        memo.SetFirstRefitMethod(null);

        var computed = memo.TryGetFirstRefitMethod(out var remembered);

        await Assert.That(computed).IsTrue();
        await Assert.That(remembered).IsNull();
    }

    /// <summary>Verifies a fresh memo reports that the first inherited candidate scan has not run.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InheritedCandidateStartsUncomputed(CancellationToken cancellationToken)
    {
        var (model, _, _) = await CreateModelAsync(cancellationToken);

        var computed = SyntaxTreeScanMemo.For(model).TryGetFirstInheritedCandidate(out var candidate);

        await Assert.That(computed).IsFalse();
        await Assert.That(candidate).IsNull();
    }

    /// <summary>Verifies a remembered inherited candidate is returned.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InheritedCandidateIsRemembered(CancellationToken cancellationToken)
    {
        var (model, _, declaration) = await CreateModelAsync(cancellationToken);
        var memo = SyntaxTreeScanMemo.For(model);
        memo.SetFirstInheritedCandidate(declaration);

        var computed = memo.TryGetFirstInheritedCandidate(out var remembered);

        await Assert.That(computed).IsTrue();
        await Assert.That(remembered).IsSameReferenceAs(declaration);
    }

    /// <summary>Verifies an inherited candidate scan that found nothing is remembered as computed.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InheritedCandidateRemembersNull(CancellationToken cancellationToken)
    {
        var (model, _, _) = await CreateModelAsync(cancellationToken);
        var memo = SyntaxTreeScanMemo.For(model);
        memo.SetFirstInheritedCandidate(null);

        var computed = memo.TryGetFirstInheritedCandidate(out var remembered);

        await Assert.That(computed).IsTrue();
        await Assert.That(remembered).IsNull();
    }

    /// <summary>Verifies the two remembered scans are independent of each other.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ScansAreIndependent(CancellationToken cancellationToken)
    {
        var (model, method, declaration) = await CreateModelAsync(cancellationToken);
        var memo = SyntaxTreeScanMemo.For(model);

        memo.SetFirstRefitMethod(method);
        await Assert.That(memo.TryGetFirstInheritedCandidate(out _)).IsFalse();

        var otherModel = (await CreateModelAsync(cancellationToken)).Model;
        var otherMemo = SyntaxTreeScanMemo.For(otherModel);
        otherMemo.SetFirstInheritedCandidate(declaration);
        await Assert.That(otherMemo.TryGetFirstRefitMethod(out _)).IsFalse();
    }

    /// <summary>Creates a semantic model with the sample method and interface declarations.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>The model, a method declaration and an interface declaration of its tree.</returns>
    private static async Task<(Microsoft.CodeAnalysis.SemanticModel Model, MethodDeclarationSyntax Method, InterfaceDeclarationSyntax Declaration)> CreateModelAsync(
        CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(Source, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var nodes = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().ToArray();
        return (model, nodes.OfType<MethodDeclarationSyntax>().Single(), nodes.OfType<InterfaceDeclarationSyntax>().Single());
    }
}
