// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Verifies how the generated factory registration is hooked to assembly load.</summary>
public sealed class ModuleInitializerSupportTests
{
    /// <summary>The generated factory module's hint name.</summary>
    private const string FactoryModuleHintName = "Generated.g.cs";

    /// <summary>The generated polyfill's hint name.</summary>
    private const string PolyfillHintName = "ModuleInitializerAttribute.g.cs";

    /// <summary>A minimal source file for compilations that only need to exist.</summary>
    private const string MarkerSource = "namespace Sample { public sealed class Marker { } }";

    /// <summary>The assembly name of the consuming compilation in these tests.</summary>
    private const string ConsumerAssemblyName = "Consumer";

    /// <summary>The framework check the guarded registration carries.</summary>
    private const string FrameworkCheck = "#if NET5_0_OR_GREATER";

    /// <summary>Verifies a compilation that defines the attribute needs no polyfill.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task CompilationWithTheAttributeIsUnguarded()
    {
        var compilation = Fixture.CreateLibrary(CSharpSyntaxTree.ParseText("namespace Sample; public sealed class Marker { }"));

        await Assert.That(InterfaceStubGeneratorV2.DetectModuleInitializerSupport(compilation)).IsEqualTo(ModuleInitializerSupport.Unguarded);
    }

    /// <summary>Verifies a compilation without the attribute asks for the polyfill.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task CompilationWithoutTheAttributeNeedsThePolyfill()
    {
        var compilation = CSharpCompilation.Create(
            "NoReferences",
            [CSharpSyntaxTree.ParseText(MarkerSource)]);

        await Assert.That(InterfaceStubGeneratorV2.DetectModuleInitializerSupport(compilation)).IsEqualTo(ModuleInitializerSupport.UnguardedWithPolyfill);
    }

    /// <summary>Verifies a language older than C# 9 keeps the registration guarded.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task OldLanguageVersionStaysGuarded()
    {
        var tree = CSharpSyntaxTree.ParseText(
            MarkerSource,
            CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp8));
        var compilation = CSharpCompilation.Create("OldLanguage", [tree]);

        await Assert.That(InterfaceStubGeneratorV2.DetectModuleInitializerSupport(compilation)).IsEqualTo(ModuleInitializerSupport.Guarded);
    }

    /// <summary>Verifies the guarded registration keeps the framework check and declares no polyfill.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task GuardedModuleKeepsTheFrameworkCheck()
    {
        var sources = Emit(ModuleInitializerSupport.Guarded);

        await Assert.That(sources[FactoryModuleHintName]).Contains(FrameworkCheck);
        await Assert.That(sources.ContainsKey(PolyfillHintName)).IsFalse();
    }

    /// <summary>Verifies the unguarded registration drops the framework check.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task UnguardedModuleDropsTheFrameworkCheck()
    {
        var sources = Emit(ModuleInitializerSupport.Unguarded);

        await Assert.That(sources[FactoryModuleHintName]).DoesNotContain(FrameworkCheck);
        await Assert.That(sources[FactoryModuleHintName]).Contains("ModuleInitializer");
        await Assert.That(sources.ContainsKey(PolyfillHintName)).IsFalse();
    }

    /// <summary>Verifies the polyfill is declared only for targets that lack the attribute.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task PolyfillModuleDeclaresTheAttributeForOlderTargets()
    {
        var sources = Emit(ModuleInitializerSupport.UnguardedWithPolyfill);

        await Assert.That(sources[FactoryModuleHintName]).DoesNotContain(FrameworkCheck);
        await Assert.That(sources[PolyfillHintName]).Contains("#if !NET5_0_OR_GREATER");
        await Assert.That(sources[PolyfillHintName]).Contains("class ModuleInitializerAttribute");
    }

    /// <summary>Verifies the trimming attribute polyfill is needed only when the compilation has no visible attribute.</summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task TrimmingAttributePolyfillIsNeededOnlyWhenTheAttributeIsNotVisible()
    {
        var withAttribute = Fixture.CreateLibrary(CSharpSyntaxTree.ParseText("namespace Sample; public sealed class Marker { }"));
        var withoutAttribute = CSharpCompilation.Create("NoReferences", [CSharpSyntaxTree.ParseText(MarkerSource)]);
        var hidden = CSharpCompilation.Create(
            "Hidden",
            [CSharpSyntaxTree.ParseText("namespace System.Diagnostics.CodeAnalysis { internal sealed class DynamicDependencyAttribute { } }")]);
        var withHiddenAttribute = CSharpCompilation.Create(
            ConsumerAssemblyName,
            [CSharpSyntaxTree.ParseText(MarkerSource)],
            [hidden.ToMetadataReference()]);

        await Assert.That(InterfaceStubGeneratorV2.NeedsDynamicDependencyPolyfill(withAttribute)).IsFalse();
        await Assert.That(InterfaceStubGeneratorV2.NeedsDynamicDependencyPolyfill(withoutAttribute)).IsTrue();
        await Assert.That(InterfaceStubGeneratorV2.NeedsDynamicDependencyPolyfill(withHiddenAttribute)).IsTrue();
    }

    /// <summary>
    /// Verifies two visible copies of the trimming attribute, which make the single-type lookup return nothing, still
    /// count as present, so the generator does not add a third copy that would raise CS0436.
    /// </summary>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task TrimmingAttributePolyfillIsNotNeededWhenSeveralVisibleCopiesExist()
    {
        const string VisibleToConsumer =
            "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Consumer\")]\n"
            + "namespace System.Diagnostics.CodeAnalysis { internal sealed class DynamicDependencyAttribute : System.Attribute { } }";
        var first = Fixture.CreateLibrary(CSharpSyntaxTree.ParseText(VisibleToConsumer)).WithAssemblyName("FirstPolyfill");
        var second = Fixture.CreateLibrary(CSharpSyntaxTree.ParseText(VisibleToConsumer)).WithAssemblyName("SecondPolyfill");
        var consumer = CSharpCompilation.Create(
            ConsumerAssemblyName,
            [CSharpSyntaxTree.ParseText(MarkerSource)],
            [first.ToMetadataReference(), second.ToMetadataReference()]);

        await Assert.That(consumer.GetTypeByMetadataName("System.Diagnostics.CodeAnalysis.DynamicDependencyAttribute")).IsNull();
        await Assert.That(InterfaceStubGeneratorV2.NeedsDynamicDependencyPolyfill(consumer)).IsFalse();
    }

    /// <summary>Verifies an open generic client on a framework without the trimming attribute gets the attribute declared.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task that represents the asynchronous test operation.</returns>
    [Test]
    public async Task OpenGenericClientDeclaresTheTrimmingAttributeWhenTheFrameworkLacksIt(CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(
            """
            using Refit;
            using System.Threading.Tasks;
            namespace Sample { public interface IGenericApi<T> where T : class { [Get("/items")] Task<T> Get(); } }
            """,
            cancellationToken: cancellationToken);
        var root = await tree.GetRootAsync(cancellationToken);
        var (_, model) = Parser.GenerateInterfaceStubs(
            Fixture.CreateLibrary(tree),
            null,
            generatedRequestBuilding: true,
            emitGeneratedCodeMarkers: true,
            [.. root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>()],
            [.. root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InterfaceDeclarationSyntax>()],
            cancellationToken);
        Dictionary<string, string> sources = [];

        SharedInfrastructureEmission.EmitGeneratedFactoryModule(
            model,
            "// header",
            (name, text) => sources[name] = text.ToString(),
            ModuleInitializerSupport.Unguarded,
            needsDynamicDependencyPolyfill: true);

        await Assert.That(sources["DynamicDependencyAttribute.g.cs"]).Contains("class DynamicDependencyAttribute");
    }

    /// <summary>Emits the factory module for an empty set of interfaces.</summary>
    /// <param name="support">The module initializer support to emit for.</param>
    /// <returns>The emitted sources by hint name.</returns>
    private static Dictionary<string, string> Emit(ModuleInitializerSupport support)
    {
        var model = new ContextGenerationModel(ConsumerAssemblyName, "Generated", true, true, []);
        Dictionary<string, string> sources = [];

        SharedInfrastructureEmission.EmitGeneratedFactoryModule(
            model,
            "// header",
            (name, text) => sources[name] = text.ToString(),
            support);

        return sources;
    }
}
