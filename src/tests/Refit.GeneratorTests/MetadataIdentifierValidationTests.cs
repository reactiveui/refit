// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Verifies the generator refuses names from referenced metadata that are not valid C# identifiers.</summary>
public sealed class MetadataIdentifierValidationTests
{
    /// <summary>The name placed in the contract assembly, then rewritten in its metadata.</summary>
    private const string Marker = "Zq9Marker";

    /// <summary>The rewritten name: the same byte length, but able to end a construct and start a new statement.</summary>
    private const string InvalidMarker = "Zq9)Mark;";

    /// <summary>The diagnostic reported for a name that is not a valid C# identifier.</summary>
    private const string InvalidMetadataIdentifierId = "RF017";

    /// <summary>The diagnostic reported for a paged method the generator cannot build.</summary>
    private const string InvalidPagedMethodId = "RF013";

    /// <summary>The hint name of the client generated for the consumer interface.</summary>
    private const string ClientHint = "IClient.g.cs";

    /// <summary>Data types whose member names the generator reads but RF017 does not check: page and form bodies.</summary>
    private const string DataContractSource =
        $$"""
          using System.Collections.Generic;

          namespace Contracts
          {
              public class ListPage
              {
                  public List<string>? {{Marker}} { get; set; }

                  public string? Next { get; set; }
              }

              public class CursorPage
              {
                  public List<string>? Items { get; set; }

                  public string? {{Marker}} { get; set; }
              }

              public class Form
              {
                  public string? {{Marker}} { get; set; }
              }

              public class Filter
              {
                  public string? {{Marker}} { get; set; }

                  public int Count { get; set; }
              }

              public enum Level
              {
                  {{Marker}} = 1,
                  Other = 2,
              }

              public interface IGeneric<{{Marker}}>
              {
                  [Refit.Get("/items")]
                  System.Threading.Tasks.Task<{{Marker}}> Get();
              }
          }
          """;

    /// <summary>The consumer interface, which inherits the contract interface from the referenced assembly.</summary>
    private const string ConsumerSource =
        """
        using System.Threading.Tasks;
        using Refit;

        namespace Consumer
        {
            public interface IClient : Contracts.IContract
            {
                [Get("/own")]
                Task<string> Own();
            }
        }
        """;

    /// <summary>The member used when a case puts the marker in the contract interface's base list instead.</summary>
    private const string PlainMember = "[Get(\"/items\")] Task<string> Get();";

    /// <summary>Gets contract interfaces that each put <see cref="Marker"/> in one place the generator writes out.</summary>
    /// <returns>The contract interface's base list and member.</returns>
    public static IEnumerable<(string Bases, string Member)> ContractShapes() =>
    [
        (string.Empty, $"[Get(\"/items\")] Task<string> Get([Query] string {Marker});"),
        (string.Empty, $"[Get(\"/items\")] Task<string> {Marker}();"),
        (string.Empty, $"[Get(\"/items\")] Task<string> Get<{Marker}>([Query] {Marker} value);"),
        (string.Empty, $"string {Marker} {{ get; }}"),
        (string.Empty, $"[Get(\"/items\")] Task<global::{Marker}.Item> Get();"),
        (string.Empty, $"[Post(\"/items\")] Task<string> Send([Body] global::{Marker}.Item value);"),
        (string.Empty, $"[Get(\"/items\")] Task<{Marker}> Get();"),
        (string.Empty, $"[Get(\"/items\")] Task<(int {Marker}, int Other)> Get();"),
        ($" : global::{Marker}.IOther", PlainMember),
    ];

    /// <summary>Verifies the unchanged contract still produces a client, so the rewritten case fails for the rewritten name alone.</summary>
    /// <param name="bases">The contract interface's base list.</param>
    /// <param name="member">The contract member.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(ContractShapes))]
    public async Task ValidNames_GenerateTheClient(string bases, string member, CancellationToken cancellationToken)
    {
        var result = Fixture.RunGenerator(CreateConsumer(bases, member, rewrite: false), true, false, null);
        var diagnostics = await Fixture.AnalyzeAsync(result, true, false, cancellationToken);

        await Assert.That(diagnostics.Any(static diagnostic => diagnostic.Id == InvalidMetadataIdentifierId)).IsFalse();
        await Assert.That(result.GeneratedSources.ContainsKey(ClientHint)).IsTrue();
    }

    /// <summary>Verifies a name that is not a C# identifier reports RF017 and generates no client to inject into.</summary>
    /// <param name="bases">The contract interface's base list.</param>
    /// <param name="member">The contract member.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(ContractShapes))]
    public async Task InvalidNames_ReportRF017AndGenerateNoClient(string bases, string member, CancellationToken cancellationToken)
    {
        var result = Fixture.RunGenerator(CreateConsumer(bases, member, rewrite: true), true, false, null);
        var diagnostics = await Fixture.AnalyzeAsync(result, true, false, cancellationToken);

        var diagnostic = await Assert.That(diagnostics.SingleOrDefault(static diagnostic => diagnostic.Id == InvalidMetadataIdentifierId)).IsNotNull();
        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Error);
        await Assert.That(diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)).Contains(InvalidMarker);
        await Assert.That(result.GeneratedSources.ContainsKey(ClientHint)).IsFalse();
        await Assert.That(result.GeneratedSources.Values.Any(static source => source.Contains(InvalidMarker, StringComparison.Ordinal))).IsFalse();
    }

    /// <summary>Verifies the whole-compilation parser also leaves out an interface with an invalid name and reports RF017.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Parser_InvalidName_ReportsRF017AndBuildsNoModel(CancellationToken cancellationToken)
    {
        var consumer = CreateConsumer(string.Empty, $"[Get(\"/items\")] Task<string> {Marker}();", rewrite: true);
        var root = await consumer.SyntaxTrees.Single().GetRootAsync(cancellationToken);

        var (diagnostics, model) = Parser.GenerateInterfaceStubs(
            consumer,
            null,
            generatedRequestBuilding: true,
            emitGeneratedCodeMarkers: true,
            [.. root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>()],
            [.. root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InterfaceDeclarationSyntax>()],
            cancellationToken);

        var diagnostic = await Assert.That(diagnostics.SingleOrDefault(static diagnostic => diagnostic.Id == InvalidMetadataIdentifierId)).IsNotNull();
        await Assert.That(diagnostic.Location.IsInSource).IsTrue();
        await Assert.That(model.Interfaces).IsEmpty();
    }

    /// <summary>Verifies a page member with an invalid metadata name is reported as RF013 and never written into the client.</summary>
    /// <param name="paged">The <c>[Paged]</c> arguments and page type of the consumer method, after <c>{0}</c> is filled with the member name.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments("[Paged(Next = \"Next\")] PagedEnumerable<Contracts.ListPage, string>")]
    [Arguments("[Paged(Items = \"Items\", Next = \"{0}\")] PagedEnumerable<Contracts.CursorPage, string>")]
    public async Task PageMemberWithInvalidName_ReportsRF013(string paged, CancellationToken cancellationToken)
    {
        var method = string.Format(System.Globalization.CultureInfo.InvariantCulture, paged, InvalidMarker);
        var consumer = CompileAgainstContract(DataContractSource, BuildClientSource($"[Get(\"/a\")] {method} A([PageToken] string? token);"), rewrite: true);
        var result = Fixture.RunGenerator(consumer, true, false, null);
        var diagnostics = await Fixture.AnalyzeAsync(result, true, false, cancellationToken);

        var diagnostic = await Assert.That(diagnostics.SingleOrDefault(static diagnostic => diagnostic.Id == InvalidPagedMethodId)).IsNotNull();
        await Assert.That(diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)).Contains("is not a valid C# identifier");
        await Assert.That(result.GeneratedSources.Values.Any(static source => source.Contains(InvalidMarker, StringComparison.Ordinal))).IsFalse();
    }

    /// <summary>Verifies a form body with an invalid property name is sent through the run-time form map instead of generated code.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task FormBodyWithInvalidPropertyName_UsesTheRuntimeFormMap(CancellationToken cancellationToken)
    {
        var consumer = CompileAgainstContract(
            DataContractSource,
            BuildClientSource("[Post(\"/f\")] Task Send([Body(BodySerializationMethod.UrlEncoded)] Contracts.Form form);"),
            rewrite: true);
        var result = Fixture.RunGenerator(consumer, true, false, null);
        var diagnostics = await Fixture.AnalyzeAsync(result, true, false, cancellationToken);

        await Assert.That(diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(result.GeneratedSources.ContainsKey(ClientHint)).IsTrue();
        await Assert.That(result.GeneratedSources.Values.Any(static source => source.Contains(InvalidMarker, StringComparison.Ordinal))).IsFalse();
    }

    /// <summary>Verifies a query object property with an invalid metadata name sends the parameter through the run-time path.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task QueryObjectInvalidPropertyUsesRuntimePath(CancellationToken cancellationToken)
    {
        var consumer = CompileAgainstContract(
            DataContractSource,
            BuildClientSource("[Get(\"/q\")] Task<string> Find([Query] Contracts.Filter filter);"),
            rewrite: true);
        var result = Fixture.RunGenerator(consumer, true, false, null);
        var diagnostics = await Fixture.AnalyzeAsync(result, true, false, cancellationToken);

        await Assert.That(diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)).IsEmpty();
        await Assert.That(result.GeneratedSources.ContainsKey(ClientHint)).IsTrue();
        await Assert.That(result.GeneratedSources.Values.Any(static source => source.Contains(InvalidMarker, StringComparison.Ordinal))).IsFalse();
    }

    /// <summary>Verifies an enum member with an invalid metadata name is written as a cast of its constant, never as its name.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task EnumMemberInvalidNameIsCastConstant(CancellationToken cancellationToken)
    {
        var consumer = CompileAgainstContract(
            DataContractSource,
            BuildClientSource("[Get(\"/q\")] Task<string> Find([Query] Contracts.Level level);"),
            rewrite: true);
        var result = Fixture.RunGenerator(consumer, true, false, null);
        var diagnostics = await Fixture.AnalyzeAsync(result, true, false, cancellationToken);

        await Assert.That(diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)).IsEmpty();
        var client = result.GeneratedSources[ClientHint];
        await Assert.That(client).Contains("case (global::Contracts.Level)(1):");
        await Assert.That(client).Contains("case global::Contracts.Level.@Other:");

        // The member's name is only ever a quoted URL value, never code.
        await Assert.That(client).Contains($"return \"{InvalidMarker}\";");
        await Assert.That(client.Replace($"\"{InvalidMarker}\"", string.Empty, StringComparison.Ordinal)).DoesNotContain(InvalidMarker);
        await Assert.That(result.CompilationErrors).IsEmpty();
    }

    /// <summary>Verifies the validator finds the invalid name of a generic interface's own type parameter.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task InvalidTypeParameterNameIsFound()
    {
        var invalid = CompileAgainstContract(DataContractSource, ConsumerSource, rewrite: true);
        var valid = CompileAgainstContract(DataContractSource, ConsumerSource, rewrite: false);

        var invalidSymbol = invalid.GetTypeByMetadataName("Contracts.IGeneric`1");
        var validSymbol = valid.GetTypeByMetadataName("Contracts.IGeneric`1");

        await Assert.That(MetadataIdentifierValidation.FindInvalidIdentifier(invalidSymbol!)).IsEqualTo(InvalidMarker);
        await Assert.That(MetadataIdentifierValidation.FindInvalidIdentifier(validSymbol!)).IsNull();
    }

    /// <summary>Builds a consumer that declares its own Refit interface.</summary>
    /// <param name="member">The interface member.</param>
    /// <returns>The consumer source.</returns>
    private static string BuildClientSource(string member) =>
        $$"""
          using System.Threading.Tasks;
          using Refit;

          namespace Consumer
          {
              public interface IClient
              {
                  {{member}}
              }
          }
          """;

    /// <summary>Compiles a contract assembly, optionally rewrites the marker in its metadata, and builds a consumer of it.</summary>
    /// <param name="bases">The contract interface's base list.</param>
    /// <param name="member">The contract member.</param>
    /// <param name="rewrite">Whether to rewrite the marker into an invalid name.</param>
    /// <returns>The consumer compilation.</returns>
    /// <exception cref="InvalidOperationException">The contract did not compile, or does not contain the marker.</exception>
    private static CSharpCompilation CreateConsumer(string bases, string member, bool rewrite)
    {
        var contractSource =
            $$"""
              using System.Threading.Tasks;
              using Refit;

              namespace {{Marker}}
              {
                  public class Item { }

                  public interface IOther { }
              }

              namespace Contracts
              {
                  public class {{Marker}} { }

                  public interface IContract{{bases}}
                  {
                      {{member}}
                  }
              }
              """;
        return CompileAgainstContract(contractSource, ConsumerSource, rewrite);
    }

    /// <summary>Compiles a contract assembly, optionally rewrites the marker in its metadata, and builds a consumer of it.</summary>
    /// <param name="contractSource">The contract assembly source.</param>
    /// <param name="consumerSource">The consumer source.</param>
    /// <param name="rewrite">Whether to rewrite the marker into an invalid name.</param>
    /// <returns>The consumer compilation.</returns>
    /// <exception cref="InvalidOperationException">The contract did not compile, or does not contain the marker.</exception>
    private static CSharpCompilation CompileAgainstContract(string contractSource, string consumerSource, bool rewrite)
    {
        var contract = Fixture.CreateNamedLibrary("Contracts", CSharpSyntaxTree.ParseText(contractSource));
        using var image = new MemoryStream();
        var emitted = contract.Emit(image);
        if (!emitted.Success)
        {
            throw new InvalidOperationException($"The contract did not compile: {string.Join(", ", emitted.Diagnostics)}");
        }

        var bytes = image.ToArray();
        if (rewrite)
        {
            ReplaceAll(bytes, "Zq9Marker"u8, "Zq9)Mark;"u8);
        }

        return Fixture.CreateNamedLibrary("Consumer", CSharpSyntaxTree.ParseText(consumerSource))
            .AddReferences(MetadataReference.CreateFromImage(bytes));
    }

    /// <summary>Replaces every occurrence of a byte sequence in place, requiring at least one.</summary>
    /// <param name="bytes">The assembly image.</param>
    /// <param name="find">The bytes to find.</param>
    /// <param name="replacement">The replacement, of the same length.</param>
    /// <exception cref="InvalidOperationException">The bytes were not found.</exception>
    private static void ReplaceAll(byte[] bytes, ReadOnlySpan<byte> find, ReadOnlySpan<byte> replacement)
    {
        var found = 0;
        for (var index = bytes.AsSpan().IndexOf(find); index >= 0; index = NextIndex(bytes, find, index))
        {
            replacement.CopyTo(bytes.AsSpan(index));
            found++;
        }

        if (found == 0)
        {
            throw new InvalidOperationException("The contract assembly does not contain the marker.");
        }
    }

    /// <summary>Finds the next occurrence of a byte sequence after a given index.</summary>
    /// <param name="bytes">The assembly image.</param>
    /// <param name="find">The bytes to find.</param>
    /// <param name="previous">The index of the previous occurrence.</param>
    /// <returns>The next index, or -1.</returns>
    private static int NextIndex(byte[] bytes, ReadOnlySpan<byte> find, int previous)
    {
        var start = previous + find.Length;
        var next = bytes.AsSpan(start).IndexOf(find);
        return next < 0 ? -1 : start + next;
    }
}
