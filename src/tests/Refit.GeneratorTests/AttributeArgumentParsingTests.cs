// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Tests how attribute arguments are rendered and read when they take unusual shapes.</summary>
public sealed class AttributeArgumentParsingTests
{
    /// <summary>The metadata name of the sample attribute type.</summary>
    private const string SampleAttributeName = "SampleAttribute";

    /// <summary>The source of the sample attribute and the classes that apply it.</summary>
    private const string Source =
        """
        using System;

        public enum Mode { A = 0, B = 1 }

        public enum Small : byte { X = 0, Y = 1 }

        [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
        public sealed class SampleAttribute : Attribute
        {
            public SampleAttribute(object value) { }

            public SampleAttribute(Type type) { }

            public SampleAttribute(string[] values) { }

            public Mode Other { get; set; }

            public Small Compression { get; set; }

            public Small CompressionLevel { get; set; }

            public int Count { get; set; }
        }

        [Sample(Mode.B)] public class EnumArgument { }

        [Sample(typeof(string))] public class TypeArgument { }

        [Sample((Type)null)] public class NullTypeArgument { }

        [Sample(new[] { "a", null })] public class ArrayArgument { }

        [Sample((string[])null)] public class NullArrayArgument { }

        [Sample((object)null)] public class NullObjectArgument { }

        [Sample(42)] public class PrimitiveArgument { }

        [Sample(Mode.A, Other = Mode.B, Compression = Small.Y, CompressionLevel = Small.Y, Count = 3)]
        public class NamedArguments { }

        public interface IShape
        {
            string Name { get; }

            int Sides { get; }
        }
        """;

    /// <summary>Verifies each constant shape renders as the C# expression that recreates it.</summary>
    /// <param name="typeName">The class that carries the attribute.</param>
    /// <param name="expected">The expected source expression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("EnumArgument", "(global::Mode)1")]
    [Arguments("TypeArgument", "typeof(string)")]
    [Arguments("NullTypeArgument", "null")]
    [Arguments("ArrayArgument", "new[] { \"a\", null }")]
    [Arguments("NullArrayArgument", "null")]
    [Arguments("NullObjectArgument", "null")]
    [Arguments("PrimitiveArgument", "42")]
    public async Task ConstantRendersExpression(string typeName, string expected)
    {
        var (compilation, context) = Create();
        var argument = GetAttribute(compilation, typeName).ConstructorArguments.Single();

        var rendered = RequestParameterKindParsing.ConstantValueToString(argument, context);

        await Assert.That(rendered).IsEqualTo(expected);
    }

    /// <summary>Verifies a parameter attribute whose array argument is null still gets a generated client.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullArrayAttributeArgumentGeneratesClient()
    {
        const string source =
            """
            using System;
            using System.Threading.Tasks;
            using Refit;

            namespace NullArrayTest;

            [AttributeUsage(AttributeTargets.Parameter)]
            public sealed class TagsAttribute : Attribute
            {
                public TagsAttribute(string[] values) { }
            }

            public interface IApi
            {
                [Get("/a")]
                Task<string> A([Tags((string[])null)] int id);
            }
            """;

        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);

        await Assert.That(result.GeneratorDiagnostics.Select(static diagnostic => diagnostic.Id).ToArray()).DoesNotContain("CS8785");
        await Assert.That(result.GeneratedSources.ContainsKey("IApi.g.cs")).IsTrue();
        await Assert.That(result.GeneratedSources["IApi.g.cs"]).Contains("new global::NullArrayTest.TagsAttribute(null)");
    }

    /// <summary>Verifies a named argument that is not one of the body attribute's own leaves its defaults in place.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BodyAttributeKeepsDefaults()
    {
        var (compilation, _) = Create();

        var info = RequestBodyParsing.ParseBodyAttribute(GetAttribute(compilation, "NamedArguments"));

        await Assert.That(info.SerializationMethod).IsEqualTo("Default");
        await Assert.That(info.Compression).IsEqualTo("Default");
        await Assert.That(info.CompressionLevel).IsEqualTo("Optimal");
    }

    /// <summary>Verifies the form field builder stops at an interface, whose base chain has no end object.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InterfaceFieldsAreRead()
    {
        var (compilation, context) = Create();
        var shape = compilation.GetTypeByMetadataName("IShape")!;

        var fields = RequestBodyParsing.TryBuildObjectFields(shape, [shape], context);

        await Assert.That(fields).IsNotNull();
        await Assert.That(fields!.Select(static field => field.PropertyName).ToArray()).IsEquivalentTo(["Name", "Sides"], System.Collections.Generic.EqualityComparer<string>.Default);
    }

    /// <summary>Gets the first attribute applied to a type of the sample source.</summary>
    /// <param name="compilation">The compilation.</param>
    /// <param name="typeName">The type name.</param>
    /// <returns>The attribute data.</returns>
    private static AttributeData GetAttribute(CSharpCompilation compilation, string typeName) =>
        compilation.GetTypeByMetadataName(typeName)!.GetAttributes().Single(static attribute => attribute.AttributeClass?.Name == SampleAttributeName);

    /// <summary>Compiles the sample source and creates a generation context over it.</summary>
    /// <returns>The compilation and a context.</returns>
    private static (CSharpCompilation Compilation, InterfaceGenerationContext Context) Create()
    {
        var compilation = Fixture.CreateLibrary(CSharpSyntaxTree.ParseText(Source));
        var context = new InterfaceGenerationContext(
            [],
            new GenerationOptionsModel(string.Empty, true, false),
            new GenerationSymbolsModel(null, compilation.RequireType("Refit.HttpMethodAttribute"), null, null, compilation, null, [], null),
            new GenerationCapabilitiesModel(false, false, false, false),
            new GenerationCachesModel([], [with(SymbolEqualityComparer.Default)], [with(SymbolEqualityComparer.Default)], [with(SymbolEqualityComparer.Default)]));
        return (compilation, context);
    }
}
