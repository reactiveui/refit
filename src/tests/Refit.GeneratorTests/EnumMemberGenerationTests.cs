// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.GeneratorTests;

/// <summary>Verifies every request position that carries an enum gets a compile-time <c>[EnumMember]</c> map.</summary>
public sealed class EnumMemberGenerationTests
{
    /// <summary>The hint name of the generated client.</summary>
    private const string GeneratedClientHintName = "IGeneratedClient.g.cs";

    /// <summary>The name of the generated enum formatting helper.</summary>
    private const string EnumHelper = "______FormatEnumValue";

    /// <summary>The renamed enum value the generated map must carry.</summary>
    private const string CustomValue = "\"custom-value\"";

    /// <summary>The enum and model declarations shared by every test.</summary>
    private const string Declarations =
        """
        using System.Collections.Generic;
        using System.Runtime.Serialization;
        using System.Threading.Tasks;
        using Refit;

        namespace RefitGeneratorTest;

        public enum Mode
        {
            Plain = 0,

            [EnumMember(Value = "custom-value")]
            Custom = 1,
        }

        public class Inner
        {
            public Mode Mode { get; set; }
        }

        public class Filter
        {
            public Inner Inner { get; set; }

            public Mode Direct { get; set; }
        }

        public class QueryModel
        {
            public Mode Mode { get; set; }

            public Mode? Maybe { get; set; }

            public List<Mode> Modes { get; set; }

            public Dictionary<string, Mode> ByName { get; set; }
        }

        public class FormModel
        {
            public Mode Mode { get; set; }

            public List<Mode> Modes { get; set; }

            public Dictionary<string, Mode> ByName { get; set; }
        }

        """;

    /// <summary>Verifies each position that carries an enum emits the generated helper with the renamed member.</summary>
    /// <param name="method">The Refit method declaration under test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("[Get(\"/m/{mode}\")] Task Get(Mode mode);")]
    [Arguments("[Get(\"/m/{mode}\")] Task Get(Mode? mode);")]
    [Arguments("[Get(\"/m/{filter.Direct}\")] Task Get(Filter filter);")]
    [Arguments("[Get(\"/m/{filter.Inner.Mode}\")] Task Get(Filter filter);")]
    [Arguments("[Get(\"/m\")] Task Get(Mode mode);")]
    [Arguments("[Get(\"/m\")] Task Get(Mode? maybe);")]
    [Arguments("[Get(\"/m\")] Task Get(List<Mode> modes);")]
    [Arguments("[Get(\"/m\")] Task Get(Mode[] modes);")]
    [Arguments("[Get(\"/m\")] Task Get(Dictionary<string, Mode> byName);")]
    [Arguments("[Get(\"/m\")] Task Get(Dictionary<Mode, string> byMode);")]
    [Arguments("[Get(\"/m\")] Task Get(QueryModel query);")]
    [Arguments("[Get(\"/m\")] Task Get([QueryName] Mode flag);")]
    [Arguments("[Get(\"/m\")] Task Get([QueryName] List<Mode> flags);")]
    [Arguments("[Post(\"/m\")] Task Post([Body(BodySerializationMethod.UrlEncoded)] FormModel form);")]
    public async Task EnumPositionsEmitTheGeneratedMap(string method)
    {
        var generated = await GenerateAsync(method);

        await Assert.That(generated).Contains(EnumHelper);
        await Assert.That(generated).Contains(CustomValue);
    }

    /// <summary>Verifies a form body renders enum fields, enum collections and enum dictionary values through the generated map.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FormBodyEnumsRenderThroughTheGeneratedMapWhenFormattingIsDefault()
    {
        var generated = await GenerateAsync("[Post(\"/m\")] Task Post([Body(BodySerializationMethod.UrlEncoded)] FormModel form);");

        await Assert.That(generated).Contains($"refitUseDefaultFormFormatting ? ({EnumHelper}");
        await Assert.That(generated).Contains("AddFormCollection(");
        await Assert.That(generated).Contains(".Key.ToString()");
    }

    /// <summary>Verifies a nested route chain closes the null-conditional chain before unwrapping the enum.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedRouteChainEnumClosesTheNullConditionalBeforeUnwrapping()
    {
        var generated = await GenerateAsync("[Get(\"/m/{filter.Inner.Mode}\")] Task Get(Filter filter);");

        await Assert.That(generated).Contains("?.");
        await Assert.That(generated).Contains(").Value");
    }

    /// <summary>Verifies an enum with duplicate constants gets one case per distinct value and never the formatter-only path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DuplicateConstantsKeepOneCasePerValue()
    {
        const string source =
            """
            using System.Threading.Tasks;
            using Refit;

            namespace RefitGeneratorTest;

            public enum Duplicated { First = 1, Alias = 1, Other = 2 }

            public interface IGeneratedClient
            {
                [Get("/d/{value}")]
                Task Get(Duplicated value);
            }
            """;

        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);
        var generated = result.GeneratedSources[GeneratedClientHintName];

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        await Assert.That(generated).Contains(EnumHelper);
        await Assert.That(generated).Contains("Duplicated.@First");
        await Assert.That(generated).DoesNotContain("Duplicated.@Alias");
    }

    /// <summary>Generates a client containing one method and returns its source after checking it compiles.</summary>
    /// <param name="method">The Refit method declaration.</param>
    /// <returns>The generated client source.</returns>
    private static async Task<string> GenerateAsync(string method)
    {
        var source = $$"""
                       {{Declarations}}
                       public interface IGeneratedClient
                       {
                           {{method}}
                       }
                       """;
        var result = Fixture.RunGenerator(source, generatedRequestBuilding: true);

        await Assert.That(result.CompilesWithoutErrors).IsTrue();
        return result.GeneratedSources[GeneratedClientHintName];
    }
}
