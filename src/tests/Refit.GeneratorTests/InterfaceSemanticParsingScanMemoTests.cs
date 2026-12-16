// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Tests that the memoized tree scans in <see cref="InterfaceSemanticParsing"/> never change what is parsed.</summary>
public sealed class InterfaceSemanticParsingScanMemoTests
{
    /// <summary>A tree where two interfaces each declare a Refit method directly.</summary>
    private const string DirectSource =
        """
        using System.Threading.Tasks;
        using Refit;
        public interface IFirst
        {
            [Get("/first")]
            Task<string> First();
        }
        public interface ISecond
        {
            [Get("/second")]
            Task<string> Second();
        }
        public interface IPlain { void Run(); }
        """;

    /// <summary>A parent tree that declares the Refit method.</summary>
    private const string ParentSource =
        """
        using System.Threading.Tasks;
        using Refit;
        public interface IParent
        {
            [Get("/items")]
            Task<string> Get();
        }
        """;

    /// <summary>A tree that declares a Refit method and an interface that inherits it.</summary>
    private const string ParentAndChildSource =
        """
        using System.Threading.Tasks;
        using Refit;
        public interface IParent
        {
            [Get("/items")]
            Task<string> Get();
        }
        public interface IChild : IParent { }
        """;

    /// <summary>The number of interfaces with Refit methods in the sample trees.</summary>
    private const int ExpectedInterfaceCount = 2;

    /// <summary>A tree whose interfaces only inherit Refit methods.</summary>
    private const string DerivedSource =
        """
        public interface IUnrelated : System.IDisposable { }
        public interface IFirstChild : IParent { }
        public interface ISecondChild : IParent { }
        """;

    /// <summary>A tree whose one Refit method uses an attribute the generator cannot discover on an interface without a base list.</summary>
    private const string UndiscoverableSource =
        """
        using System.Net.Http;
        using System.Threading.Tasks;
        public sealed class GetAttribute(string path) : Refit.HttpMethodAttribute(path)
        {
            public override HttpMethod Method => HttpMethod.Get;
        }
        public interface IUndiscoverable
        {
            [Get("/x")]
            Task<string> Run();
        }
        """;

    /// <summary>Verifies each direct Refit method parses the same on a cold memo, a warm memo and a second semantic model.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MethodParseMatchesWarmColdAndSecondModel(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(DirectSource, cancellationToken: cancellationToken);
        var methods = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(static method => method.Identifier.ValueText != "Run").ToArray();
        var cold = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var secondModel = Fixture.CreateLibrary(tree).GetSemanticModel(tree);

        var coldFirst = InterfaceSemanticParsing.ParseMethodInterface(cold, methods[0], cancellationToken);
        var coldSecond = InterfaceSemanticParsing.ParseMethodInterface(cold, methods[1], cancellationToken);
        var warmFirst = InterfaceSemanticParsing.ParseMethodInterface(cold, methods[0], cancellationToken);
        var warmSecond = InterfaceSemanticParsing.ParseMethodInterface(cold, methods[1], cancellationToken);
        var otherFirst = InterfaceSemanticParsing.ParseMethodInterface(secondModel, methods[0], cancellationToken);
        var otherSecond = InterfaceSemanticParsing.ParseMethodInterface(secondModel, methods[1], cancellationToken);

        await Assert.That(coldFirst.Length).IsEqualTo(ExpectedInterfaceCount);
        await Assert.That(coldSecond).IsEmpty();
        await Assert.That(warmFirst).IsEquivalentTo(coldFirst, new ModelComparer());
        await Assert.That(warmSecond).IsEmpty();
        await Assert.That(otherFirst).IsEquivalentTo(coldFirst, new ModelComparer());
        await Assert.That(otherSecond).IsEmpty();
        await Assert.That(SyntaxTreeScanMemo.For(cold).TryGetFirstRefitMethod(out var remembered)).IsTrue();
        await Assert.That(remembered).IsSameReferenceAs(methods[0]);
    }

    /// <summary>Verifies the answer for a method does not depend on which method warmed the memo first.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MethodParseIgnoresAskOrder(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(DirectSource, cancellationToken: cancellationToken);
        var methods = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(static method => method.Identifier.ValueText != "Run").ToArray();
        var forward = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var reverse = Fixture.CreateLibrary(tree).GetSemanticModel(tree);

        var forwardFirst = InterfaceSemanticParsing.ParseMethodInterface(forward, methods[0], cancellationToken);
        var reverseSecond = InterfaceSemanticParsing.ParseMethodInterface(reverse, methods[1], cancellationToken);
        var reverseFirst = InterfaceSemanticParsing.ParseMethodInterface(reverse, methods[0], cancellationToken);

        await Assert.That(reverseSecond).IsEmpty();
        await Assert.That(reverseFirst).IsEquivalentTo(forwardFirst, new ModelComparer());
    }

    /// <summary>Verifies a method without a Refit attribute is rejected before any tree scan runs.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PlainMethodSkipsTreeScan(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(DirectSource, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var plain = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(static method => method.Identifier.ValueText == "Run");

        var result = InterfaceSemanticParsing.ParseMethodInterface(model, plain, cancellationToken);

        await Assert.That(result).IsEmpty();
        await Assert.That(SyntaxTreeScanMemo.For(model).TryGetFirstRefitMethod(out _)).IsFalse();
    }

    /// <summary>Verifies a Refit method no discovery provider can select leaves the tree without a first method.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UndiscoverableMethodRemembersNull(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(UndiscoverableSource, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var method = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<MethodDeclarationSyntax>().Single();

        var result = InterfaceSemanticParsing.ParseMethodInterface(model, method, cancellationToken);

        await Assert.That(result).IsEmpty();
        await Assert.That(SyntaxTreeScanMemo.For(model).TryGetFirstRefitMethod(out var remembered)).IsTrue();
        await Assert.That(remembered).IsNull();
    }

    /// <summary>Verifies a cancelled scan throws and leaves nothing remembered, so the next call still finds the method.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CancelledMethodScanLeavesMemoEmpty(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(DirectSource, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var method = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<MethodDeclarationSyntax>().First();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.That(() => InterfaceSemanticParsing.ParseMethodInterface(model, method, cancelled.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(SyntaxTreeScanMemo.For(model).TryGetFirstRefitMethod(out _)).IsFalse();

        var result = InterfaceSemanticParsing.ParseMethodInterface(model, method, cancellationToken);
        await Assert.That(result.Length).IsEqualTo(ExpectedInterfaceCount);
    }

    /// <summary>Verifies the inherited interface scan gives the same models cold, warm and on a second semantic model.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InheritedParseMatchesWarmColdAndSecondModel(CancellationToken cancellationToken)
    {
        var parentTree = CSharpSyntaxTree.ParseText(ParentSource, cancellationToken: cancellationToken);
        var derivedTree = CSharpSyntaxTree.ParseText(DerivedSource, cancellationToken: cancellationToken);
        var declarations = (await derivedTree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<InterfaceDeclarationSyntax>().ToArray();
        var first = declarations.Single(static declaration => declaration.Identifier.ValueText == "IFirstChild");
        var second = declarations.Single(static declaration => declaration.Identifier.ValueText == "ISecondChild");
        var cold = Fixture.CreateLibrary(parentTree, derivedTree).GetSemanticModel(derivedTree);
        var secondModel = Fixture.CreateLibrary(parentTree, derivedTree).GetSemanticModel(derivedTree);

        var coldFirst = InterfaceSemanticParsing.ParseInheritedInterface(cold, first, cancellationToken);
        var coldSecond = InterfaceSemanticParsing.ParseInheritedInterface(cold, second, cancellationToken);
        var warmFirst = InterfaceSemanticParsing.ParseInheritedInterface(cold, first, cancellationToken);
        var warmSecond = InterfaceSemanticParsing.ParseInheritedInterface(cold, second, cancellationToken);
        var otherFirst = InterfaceSemanticParsing.ParseInheritedInterface(secondModel, first, cancellationToken);
        var otherSecond = InterfaceSemanticParsing.ParseInheritedInterface(secondModel, second, cancellationToken);

        await Assert.That(coldFirst.Length).IsEqualTo(ExpectedInterfaceCount);
        await Assert.That(coldSecond).IsEmpty();
        await Assert.That(warmFirst).IsEquivalentTo(coldFirst, new ModelComparer());
        await Assert.That(warmSecond).IsEmpty();
        await Assert.That(otherFirst).IsEquivalentTo(coldFirst, new ModelComparer());
        await Assert.That(otherSecond).IsEmpty();
        await Assert.That(SyntaxTreeScanMemo.For(cold).TryGetFirstInheritedCandidate(out var remembered)).IsTrue();
        await Assert.That(remembered).IsSameReferenceAs(first);
    }

    /// <summary>Verifies an interface with no Refit methods returns before either whole-tree scan runs.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InterfaceWithoutRefitMethodsSkipsTreeScan(CancellationToken cancellationToken)
    {
        var parentTree = CSharpSyntaxTree.ParseText(ParentSource, cancellationToken: cancellationToken);
        var derivedTree = CSharpSyntaxTree.ParseText(DerivedSource, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(parentTree, derivedTree).GetSemanticModel(derivedTree);
        var unrelated = (await derivedTree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<InterfaceDeclarationSyntax>()
            .Single(static declaration => declaration.Identifier.ValueText == "IUnrelated");

        var result = InterfaceSemanticParsing.ParseInheritedInterface(model, unrelated, cancellationToken);

        var memo = SyntaxTreeScanMemo.For(model);
        await Assert.That(result).IsEmpty();
        await Assert.That(memo.TryGetFirstRefitMethod(out _)).IsFalse();
        await Assert.That(memo.TryGetFirstInheritedCandidate(out _)).IsFalse();
    }

    /// <summary>Verifies a tree that declares a Refit method directly leaves its inherited interfaces to the method path.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DirectRefitMethodSkipsCandidateScan(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(ParentAndChildSource, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var child = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<InterfaceDeclarationSyntax>()
            .Single(static declaration => declaration.Identifier.ValueText == "IChild");

        var result = InterfaceSemanticParsing.ParseInheritedInterface(model, child, cancellationToken);

        var memo = SyntaxTreeScanMemo.For(model);
        await Assert.That(result).IsEmpty();
        await Assert.That(memo.TryGetFirstRefitMethod(out var method)).IsTrue();
        await Assert.That(method).IsNotNull();
        await Assert.That(memo.TryGetFirstInheritedCandidate(out _)).IsFalse();
    }

    /// <summary>Verifies an interface with a Refit method but no base list finds no inherited candidate, and the miss is remembered.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NoBaseListRemembersNoCandidate(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(UndiscoverableSource, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(tree).GetSemanticModel(tree);
        var declaration = (await tree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<InterfaceDeclarationSyntax>().Single();

        var result = InterfaceSemanticParsing.ParseInheritedInterface(model, declaration, cancellationToken);

        var memo = SyntaxTreeScanMemo.For(model);
        await Assert.That(result).IsEmpty();
        await Assert.That(memo.TryGetFirstInheritedCandidate(out var candidate)).IsTrue();
        await Assert.That(candidate).IsNull();
    }

    /// <summary>Verifies a cancelled inherited candidate scan throws and leaves nothing remembered.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CancelledCandidateScanLeavesMemoEmpty(CancellationToken cancellationToken)
    {
        var parentTree = CSharpSyntaxTree.ParseText(ParentSource, cancellationToken: cancellationToken);
        var derivedTree = CSharpSyntaxTree.ParseText(DerivedSource, cancellationToken: cancellationToken);
        var model = Fixture.CreateLibrary(parentTree, derivedTree).GetSemanticModel(derivedTree);
        var first = (await derivedTree.GetRootAsync(cancellationToken)).DescendantNodes().OfType<InterfaceDeclarationSyntax>()
            .Single(static declaration => declaration.Identifier.ValueText == "IFirstChild");
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.That(() => InterfaceSemanticParsing.ParseInheritedInterface(model, first, cancelled.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(SyntaxTreeScanMemo.For(model).TryGetFirstInheritedCandidate(out _)).IsFalse();

        var result = InterfaceSemanticParsing.ParseInheritedInterface(model, first, cancellationToken);
        await Assert.That(result.Length).IsEqualTo(ExpectedInterfaceCount);
    }

    /// <summary>Compares parsed interface models by value.</summary>
    private sealed class ModelComparer : IEqualityComparer<InterfaceModel>
    {
        /// <inheritdoc/>
        public bool Equals(InterfaceModel? x, InterfaceModel? y) => Equals(x, (object?)y);

        /// <inheritdoc/>
        public int GetHashCode(InterfaceModel obj) => obj.GetHashCode();
    }
}
