// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.GeneratorTests;

/// <summary>Verifies which form-body shapes the generator flattens at compile time and which keep the run-time form map.</summary>
public sealed class FormBodyFlatteningGenerationTests
{
    /// <summary>The hint name of the generated client.</summary>
    private const string GeneratedClientHintName = "IGeneratedClient.g.cs";

    /// <summary>A field count above the largest initial size of the entry list.</summary>
    private const int ManyFieldCount = 70;

    /// <summary>The entry list every straight-line form body declares.</summary>
    private const string FormEntries = "______formEntries";

    /// <summary>The run-time content call a body keeps when its shape is not fully known.</summary>
    private const string RuntimeContentCall =
        "global::Refit.GeneratedRequestRunner.CreateUrlEncodedBodyContent<global::RefitGeneratorTest.ComplexForm>(";

    /// <summary>The declarations shared by every test.</summary>
    private const string Declarations =
        """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Refit;

        namespace RefitGeneratorTest;

        public class Nested
        {
            public string Email { get; set; }
        }

        public sealed class SealedNested
        {
            public string Email { get; set; }
        }

        public sealed class AliasedNested
        {
            [AliasAs("mail")]
            public string Email { get; set; }
        }

        public readonly record struct NestedStruct(int X);

        public interface INested
        {
            string Email { get; }
        }

        public class Node
        {
            public Node Next { get; set; }
        }

        public class L1 { public L2 Next { get; set; } }
        public class L2 { public L3 Next { get; set; } }
        public class L3 { public L4 Next { get; set; } }
        public class L4 { public L5 Next { get; set; } }
        public class L5 { public L6 Next { get; set; } }
        public class L6 { public L7 Next { get; set; } }
        public class L7 { public string Leaf { get; set; } }

        public class BaseForm
        {
            public string FromBase { get; set; }
        }

        public class ComplexForm : BaseForm
        {
            public string Name { get; set; }
        {{PROPERTY}}
        }

        public interface IGeneratedClient
        {
            [Post("/f")]
            Task Submit([Body(BodySerializationMethod.UrlEncoded)] ComplexForm form);
        }
        """;

    /// <summary>The declarations for a body whose only property is the one under test.</summary>
    private const string OnlyDeclarations =
        """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Refit;

        namespace RefitGeneratorTest;

        public class Nested
        {
            public string Email { get; set; }
        }

        public class Holder
        {
            public List<Nested> Items { get; set; }
        }

        public class OnlyForm
        {
        {{PROPERTY}}
        }

        public interface IGeneratedClient
        {
            [Post("/f")]
            Task Submit([Body(BodySerializationMethod.UrlEncoded)] OnlyForm form);
        }
        """;

    /// <summary>Verifies each shape is flattened at compile time into the straight-line entry list.</summary>
    /// <param name="property">The property declaration added to the form body.</param>
    /// <param name="fragment">The generated fragment proving the shape was flattened.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("public NestedStruct? Point { get; set; }", ".Value")]
    [Arguments("public NestedStruct Required { get; set; }", ".@X")]
    [Arguments("public List<string> Tags { get; set; }", "AddFormCollection(")]
    [Arguments("public List<int?> Optional { get; set; }", "AddFormCollection(")]
    [Arguments("public List<Nested> Items { get; set; }", "FormUrlEncodedParameterFormatter.Format(")]
    [Arguments("public System.Collections.ArrayList Legacy { get; set; }", "AddFormCollection(")]
    [Arguments("public Nested[] Many { get; set; }", "AddFormCollection(")]
    [Arguments("[Query(Format = \"F2\")] public List<double> Amounts { get; set; }", "\"F2\"")]
    [Arguments("public IDictionary<string, int> Counts { get; set; }", ".Key.ToString()")]
    [Arguments("public Dictionary<string, int?> Maybe { get; set; }", ".Key.ToString()")]
    [Arguments("public Dictionary<string, List<string>> Groups { get; set; }", "AddFormCollection(")]
    [Arguments("public Dictionary<string, Dictionary<string, int>> Deep { get; set; }", "______formEntry0")]
    [Arguments("public Dictionary<int, Nested> ById { get; set; }", ".@Email")]
    [Arguments("[Query(\"-\")] public Nested Dashed { get; set; }", "\"-\"")]
    [Arguments("[Query(\"-\", \"p\")] public Nested Prefixed { get; set; }", "\"p-\"")]
    [Arguments("[Query(SerializeNull = true)] public Nested Opted { get; set; }", "string.Empty")]
    public async Task ShapeIsFlattenedAtCompileTime(string property, string fragment)
    {
        var generated = await GenerateAsync(property);

        await Assert.That(generated).Contains(fragment);
        await Assert.That(generated).Contains(FormEntries);
        await Assert.That(generated).Contains("form.@FromBase");
    }

    /// <summary>Verifies a body with a value that has no declared shape keeps the run-time form map for the whole body.</summary>
    /// <param name="property">The property declaration added to the form body.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("public object Anything { get; set; }")]
    [Arguments("public INested Contract { get; set; }")]
    [Arguments("public Dictionary<string, object> Bag { get; set; }")]
    [Arguments("public Dictionary<Nested, string> ByNested { get; set; }")]
    [Arguments("public Node Head { get; set; }")]
    [Arguments("public L1 Chain { get; set; }")]
    public async Task ShapeWithoutADeclaredTypeKeepsTheRuntimeFormMap(string property)
    {
        var generated = await GenerateAsync(property);

        await Assert.That(generated).Contains(RuntimeContentCall);
        await Assert.That(generated).DoesNotContain(FormEntries);
    }

    /// <summary>Verifies the default-formatting local is declared exactly when some value in the body has a fast path.</summary>
    /// <param name="property">The only property of the form body.</param>
    /// <param name="hasFastPath">Whether a value in the property renders through the generated fast path.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("public Dictionary<string, int> Counts { get; set; }", true)]
    [Arguments("public Dictionary<string, Nested> Offices { get; set; }", true)]
    [Arguments("public Nested Home { get; set; }", true)]
    [Arguments("public List<string> Tags { get; set; }", true)]
    [Arguments("public List<Nested> Items { get; set; }", false)]
    [Arguments("public Dictionary<string, List<Nested>> Groups { get; set; }", false)]
    [Arguments("public Holder Wrapper { get; set; }", false)]
    [Arguments("public System.Collections.IEnumerable Raw { get; set; }", false)]
    public async Task FormattingLocalIsDeclaredOnlyWhenAValueHasAFastPath(string property, bool hasFastPath)
    {
        var source = OnlyDeclarations.Replace("{{PROPERTY}}", property, StringComparison.Ordinal);
        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(result.GeneratedSources[GeneratedClientHintName].Contains("refitUseDefaultFormFormatting", StringComparison.Ordinal))
            .IsEqualTo(hasFastPath);
    }

    /// <summary>Verifies a nested value is checked against its declared type only when a derived instance is possible.</summary>
    /// <param name="property">The nested property declaration.</param>
    /// <param name="checksRuntimeType">Whether generated code compares the run-time type with the declared type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("public Nested Detail { get; set; }", true)]
    [Arguments("public Dictionary<string, Nested> ByName { get; set; }", true)]
    [Arguments("public SealedNested Detail { get; set; }", false)]
    [Arguments("public NestedStruct Detail { get; set; }", false)]
    [Arguments("public NestedStruct? Detail { get; set; }", false)]
    public async Task RuntimeTypeIsCheckedOnlyWhenADerivedInstanceIsPossible(string property, bool checksRuntimeType)
    {
        var generated = await GenerateAsync(property);

        await Assert.That(generated.Contains("GetType() == typeof(global::RefitGeneratorTest.Nested)", StringComparison.Ordinal))
            .IsEqualTo(checksRuntimeType);
        await Assert.That(generated.Contains("______formExact", StringComparison.Ordinal)).IsEqualTo(checksRuntimeType);
    }

    /// <summary>Verifies a mismatched run-time type sends the whole body through the run-time form map.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MismatchedRuntimeTypeFallsBackToTheRuntimeFormMap()
    {
        var generated = await GenerateAsync("public Nested Detail { get; set; }");

        await Assert.That(generated).Contains("______formExact = false;");
        await Assert.That(generated).Contains("? (global::System.Net.Http.HttpContent)new global::System.Net.Http.FormUrlEncodedContent(");
        await Assert.That(generated).Contains($": {RuntimeContentCall[..^1]}");
    }

    /// <summary>Verifies a body type that implements the generic dictionary without the non-generic one is a collection of entries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GenericOnlyDictionaryIsTreatedAsACollection()
    {
        const string source =
            """
            using System.Collections;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public class GenericOnly : IDictionary<string, string>
            {
                public string this[string key] { get => null; set { } }
                public ICollection<string> Keys => null;
                public ICollection<string> Values => null;
                public int Count => 0;
                public bool IsReadOnly => false;
                public void Add(string key, string value) { }
                public void Add(KeyValuePair<string, string> item) { }
                public void Clear() { }
                public bool Contains(KeyValuePair<string, string> item) => false;
                public bool ContainsKey(string key) => false;
                public void CopyTo(KeyValuePair<string, string>[] array, int arrayIndex) { }
                public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => null;
                public bool Remove(string key) => false;
                public bool Remove(KeyValuePair<string, string> item) => false;
                public bool TryGetValue(string key, out string value) { value = null; return false; }
                IEnumerator IEnumerable.GetEnumerator() => null;
            }

            public class ComplexForm
            {
                public GenericOnly Entries { get; set; }
            }

            public interface IGeneratedClient
            {
                [Post("/f")]
                Task Submit([Body(BodySerializationMethod.UrlEncoded)] ComplexForm form);
            }
            """;

        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).Contains("AddFormCollection(");
    }

    /// <summary>Verifies an empty form body still flattens straight-line and sends no entries.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BodyWithoutReadablePropertiesFlattensToNothing()
    {
        const string source =
            """
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public class EmptyForm
            {
                private string Hidden { get; set; }
            }

            public interface IGeneratedClient
            {
                [Post("/f")]
                Task Submit([Body(BodySerializationMethod.UrlEncoded)] EmptyForm form);
            }
            """;

        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).Contains(FormEntries);
    }

    /// <summary>Verifies a nested key composed from CLR names is a compile-time literal chosen while the key formatter is the default.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedKeyFromClrNamesFoldsUnderTheDefaultKeyFormatter()
    {
        var generated = await GenerateAsync("public SealedNested Inner { get; set; }");

        await Assert.That(generated).Contains("var ______formDefaultKeys = global::Refit.GeneratedRequestRunner.UsesDefaultUrlParameterKeyFormatting(refitSettings);");
        await Assert.That(generated).Contains(
            "______formDefaultKeys ? \"Inner.Email\" : ______formKey + \".\" + global::Refit.GeneratedRequestRunner.BuildQueryKey(refitSettings, \"Email\", null, null)");
    }

    /// <summary>Verifies a nested key composed only from explicit names is emitted as one literal with no key local.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedKeyFromExplicitNamesIsOneLiteral()
    {
        var generated = await GenerateAsync("[AliasAs(\"in\")] public AliasedNested Inner { get; set; }");

        await Assert.That(generated).Contains("<string?, string?>(\"in.mail\", ");
        await Assert.That(generated).DoesNotContain("______formKey");
        await Assert.That(generated).DoesNotContain("______formDefaultKeys");
    }

    /// <summary>Verifies an explicit child name under a CLR-named parent still folds, because the parent depends on the key formatter.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ExplicitChildNameUnderClrNamedParentFolds()
    {
        var generated = await GenerateAsync("public AliasedNested Inner { get; set; }");

        await Assert.That(generated).Contains("______formDefaultKeys ? \"Inner.mail\" : ______formKey + \".\" + \"mail\"");
    }

    /// <summary>Verifies a dictionary entry key is only known per request, so the keys under it are composed at run time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task KeysUnderADictionaryEntryAreComposedAtRunTime()
    {
        var generated = await GenerateAsync("public Dictionary<string, SealedNested> Map { get; set; }");

        await Assert.That(generated).Contains(" = ______formEntryKey;");
        await Assert.That(generated).Contains(" + \".\" + global::Refit.GeneratedRequestRunner.BuildQueryKey(refitSettings, \"Email\", null, null)");
        await Assert.That(generated).DoesNotContain("______formDefaultKeys");
    }

    /// <summary>Verifies the entry list is sized for every field of the body and of its nested objects.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EntryListIsSizedForNestedFields()
    {
        var generated = await GenerateAsync("public SealedNested Inner { get; set; } public AliasedNested Other { get; set; }");

        await Assert.That(generated).Contains("KeyValuePair<string?, string?>>(4);");
    }

    /// <summary>Verifies the initial size of the entry list is capped for a body with very many fields.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EntryListSizeIsCapped()
    {
        var properties = string.Concat(Enumerable.Range(0, ManyFieldCount).Select(static index => $"public string P{index} {{ get; set; }} "));

        var generated = await GenerateAsync(properties);

        await Assert.That(generated).Contains("KeyValuePair<string?, string?>>(64);");
        await Assert.That(generated).Contains("form.@P69");
    }

    /// <summary>Verifies a collection declared as repeated adds one entry per element in place, with no runner call.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RepeatedCollectionAddsEntriesInPlace()
    {
        var generated = await GenerateAsync("[Query(CollectionFormat.Multi)] public List<string> Tags { get; set; }");

        await Assert.That(generated).Contains("______formEntries.Add(new global::System.Collections.Generic.KeyValuePair<string?, string?>(______formKey, ");
        await Assert.That(generated).DoesNotContain("AddFormCollection(");
        await Assert.That(generated).DoesNotContain("______formStart");
    }

    /// <summary>Generates a client whose form body declares one extra property and returns its source after checking it compiles.</summary>
    /// <param name="property">The property declaration added to the form body.</param>
    /// <returns>The generated client source.</returns>
    private static async Task<string> GenerateAsync(string property)
    {
        var source = Declarations.Replace("{{PROPERTY}}", property, StringComparison.Ordinal);
        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        return result.GeneratedSources[GeneratedClientHintName];
    }
}
