// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.GeneratorTests;

/// <summary>Request-generation coverage for url-encoded and unrolled form-body emission branches.</summary>
public sealed partial class RequestGenerationCoverageTests
{
    /// <summary>Verifies every constructor and named argument shape of a form-body query attribute is parsed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UrlEncodedFormBodyCoversAllQueryShapes()
    {
        const string Source =
            """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public class SignupForm
            {
                [Query("d", "p", "fmt")]
                public string WithFormat { get; set; }

                [Query(CollectionFormat.Multi)]
                public List<string> Roles { get; set; }

                [Query(Format = "F2")]
                public double Amount { get; set; }

                [Query(CollectionFormat = CollectionFormat.Csv)]
                public List<int> Ids { get; set; }

                [Query(SerializeNull = true)]
                public string Note { get; set; }

                [Query(TreatAsString = true)]
                public string Treated { get; set; }

                [AliasAs(null)]
                public string Aliased { get; set; }

                public static string Ignored { get; set; }

                public string this[int index] => index.ToString();

                private string Secret { get; set; }

                public string HiddenGetter { private get; set; }

                public string WriteOnly { set { } }
            }

            public interface IGeneratedClient
            {
                [Post("/signup")]
                Task Signup([Body(BodySerializationMethod.UrlEncoded)] SignupForm form);
            }
            """;

        var result = Fixture.RunGenerator(Source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).DoesNotContain(FormFieldDescriptor);
        await Assert.That(generated).Contains("form.@WithFormat");
        await Assert.That(generated).Contains("form.@Roles");
        await Assert.That(generated).DoesNotContain("form.@Secret");
        await Assert.That(generated).DoesNotContain("form.@Ignored");
    }

    /// <summary>Verifies the form-field descriptor carries the JSON, Newtonsoft and XML names beside the explicit name.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UrlEncodedFormBodyDescriptorCarriesSerializerNames()
    {
        const string Source =
            """
            using System.Collections.Generic;
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using System.Xml.Serialization;
            using Refit;

            namespace Newtonsoft.Json
            {
                [System.AttributeUsage(System.AttributeTargets.Property)]
                public sealed class JsonPropertyAttribute : System.Attribute
                {
                    public JsonPropertyAttribute() { }

                    public JsonPropertyAttribute(string propertyName) => PropertyName = propertyName;

                    public string PropertyName { get; set; }
                }
            }

            namespace RefitGeneratorTest
            {
                public class NamedForm
                {
                    [JsonPropertyName("json_roles")]
                    [Newtonsoft.Json.JsonProperty("newtonsoft_roles")]
                    [XmlElement("xml_roles")]
                    public List<string> Roles { get; set; }

                    [AliasAs("alias")]
                    [JsonPropertyName("json_name")]
                    public string Name { get; set; }

                    [XmlAttribute]
                    public List<string> Unnamed { get; set; }
                }

                public interface IGeneratedClient
                {
                    [Post("/named")]
                    Task Submit([Body(BodySerializationMethod.UrlEncoded)] NamedForm form);
                }
            }
            """;

        var result = Fixture.RunGenerator(Source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).Contains("\"Roles\", null, \"json_roles\", \"newtonsoft_roles\", \"xml_roles\", null)");

        // An explicit name wins over every serializer name and bypasses the key formatter, so it is emitted as the key itself.
        await Assert.That(generated).Contains("<string?, string?>(\"alias\", ");
        await Assert.That(generated).DoesNotContain("\"json_name\"");
        await Assert.That(generated).Contains("\"Unnamed\", null, null, null, \"\", null)");
    }

    /// <summary>Verifies the descriptor reads serializer names given as named attribute arguments.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UrlEncodedFormBodyDescriptorReadsNamedAttributeArguments()
    {
        const string Source =
            """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using System.Xml.Serialization;
            using Refit;

            namespace Newtonsoft.Json
            {
                [System.AttributeUsage(System.AttributeTargets.Property)]
                public sealed class JsonPropertyAttribute : System.Attribute
                {
                    public string PropertyName { get; set; }
                }
            }

            namespace RefitGeneratorTest
            {
                public class NamedArgumentForm
                {
                    [Newtonsoft.Json.JsonProperty(PropertyName = "newtonsoft_named")]
                    [XmlElement(ElementName = "xml_named")]
                    public List<string> Both { get; set; }

                    [XmlAttribute(AttributeName = "attribute_named")]
                    public List<string> OnlyAttribute { get; set; }

                    [XmlElement(Namespace = "urn:other")]
                    public List<string> OtherNamedArgument { get; set; }
                }

                public interface IGeneratedClient
                {
                    [Post("/named")]
                    Task Submit([Body(BodySerializationMethod.UrlEncoded)] NamedArgumentForm form);
                }
            }
            """;

        var result = Fixture.RunGenerator(Source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).Contains("\"Both\", null, null, \"newtonsoft_named\", \"xml_named\", null)");
        await Assert.That(generated).Contains("\"OnlyAttribute\", null, null, null, \"attribute_named\", null)");
        await Assert.That(generated).Contains("\"OtherNamedArgument\", null, null, null, \"\", null)");
    }

    /// <summary>Verifies an unrolled scalar form body asks the serializer-aware key helper and guards on the name style.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnrolledFormBodyUsesSerializerAwareKeyAndStyleGuard()
    {
        const string Source =
            """
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public sealed class ScalarForm
            {
                [JsonPropertyName("json_name")]
                public string Name { get; set; }

                public string Plain { get; set; }
            }

            public interface IGeneratedClient
            {
                [Post("/scalar")]
                Task Submit([Body(BodySerializationMethod.UrlEncoded)] ScalarForm form);
            }
            """;

        var result = Fixture.RunGenerator(Source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).Contains("ContentSerializer is global::Refit.IContentSerializerNameStyle");
        await Assert.That(generated).Contains("GeneratedRequestRunner.BuildFormKey(");
        await Assert.That(generated).Contains("GeneratedRequestRunner.BuildQueryKey(");
    }

    /// <summary>Verifies an unrolled scalar form body emits the empty-value branch for a nullable
    /// <c>[Query(SerializeNull = true)]</c> field, alongside an unconditionally added value-type field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnrolledFormBodyEmitsSerializeNullEmptyBranch()
    {
        const string Source =
            """
            #nullable enable
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public sealed class NoteForm
            {
                public int Count { get; set; }

                [Query(SerializeNull = true)]
                public string? Note { get; set; }
            }

            public interface IGeneratedClient
            {
                [Post("/notes")]
                Task Submit([Body(BodySerializationMethod.UrlEncoded)] NoteForm form);
            }
            """;

        var result = Fixture.RunGenerator(Source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).DoesNotContain(ReflectiveRequestBuilderCall);
        await Assert.That(generated).Contains("string.Empty");
    }

    /// <summary>Verifies an enum with duplicate constants gets a generated map with one case per distinct value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnrolledFormBodyMapsAnEnumWithDuplicateConstants()
    {
        const string Source =
            """
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public enum Duplicated { First = 1, Alias = 1 }

            public sealed class ModeForm
            {
                public Duplicated Mode { get; set; }
            }

            public interface IGeneratedClient
            {
                [Post("/modes")]
                Task Submit([Body(BodySerializationMethod.UrlEncoded)] ModeForm form);
            }
            """;

        var result = Fixture.RunGenerator(Source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).DoesNotContain(ReflectiveRequestBuilderCall);
        await Assert.That(generated).Contains("case global::RefitGeneratorTest.Duplicated.@First:");
        await Assert.That(generated).DoesNotContain("Duplicated.@Alias");
    }

    /// <summary>Verifies form bodies of otherwise-ineligible type kinds keep the reflection content path.</summary>
    /// <param name="signature">The method signature exercising a specific ineligible body type kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("Task Post<TBody>([Body(BodySerializationMethod.UrlEncoded)] TBody body);")]
    [Arguments("Task Post<T>([Body(BodySerializationMethod.UrlEncoded)] System.Collections.Generic.List<T> body);")]
    [Arguments("Task Post([Body(BodySerializationMethod.UrlEncoded)] dynamic body);")]
    [Arguments("Task Post([Body(BodySerializationMethod.UrlEncoded)] MissingBodyType body);")]
    [Arguments("Task Post([Body(BodySerializationMethod.UrlEncoded)] int* body);")]
    public async Task IneligibleFormBodyTypeKindsUseReflectionContent(string signature)
    {
        var source =
            $$"""
              using System.Threading.Tasks;
              using Refit;

              namespace RefitGeneratorTest;

              public interface IGeneratedClient
              {
                  [Post("/x")]
                  {{signature}}
              }
              """;

        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(generated).DoesNotContain(FormFieldDescriptor);
    }

    /// <summary>Verifies a form body carrying a nested object, dictionary, or complex-element collection property is
    /// flattened straight-line at compile time instead of by the run-time form map.</summary>
    /// <param name="property">The complex property declaration.</param>
    /// <param name="fragment">The generated fragment proving the property was flattened at compile time.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("public Nested Detail { get; set; }", ".@Email")]
    [Arguments("public System.Collections.Generic.Dictionary<string, string> Extra { get; set; }", ".Key.ToString()")]
    [Arguments("public System.Collections.Generic.List<Nested> Items { get; set; }", "AddFormCollection(")]
    public async Task ComplexFormBodyPropertyIsFlattenedAtCompileTime(string property, string fragment)
    {
        var source =
            $$"""
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public class Nested
            {
                public string Email { get; set; }
            }

            public class ComplexForm
            {
                public string Name { get; set; }
                {{property}}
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
        await Assert.That(generated).Contains(fragment);
        await Assert.That(generated).Contains("______formEntries");
        await Assert.That(generated).DoesNotContain(FormFieldDescriptor);
    }

    /// <summary>Verifies url-encoded form bodies covering nullable collection entries and escaped field names.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UrlEncodedFormBodyCoversNullableCollectionAndEscapedNames()
    {
        const string Source =
            """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public sealed class Form
            {
                public List<string?>? Tags { get; set; }
                [AliasAs("we\"ird\\name")] public string? Odd { get; set; }
                public string? Plain { get; set; }
            }

            public interface IGeneratedClient
            {
                [Post("/f")]
                Task Submit([Body(BodySerializationMethod.UrlEncoded)] Form form);
            }
            """;

        var result = Fixture.RunGenerator(Source, generatedRequestBuilding: true);

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
    }
}
