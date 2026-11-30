// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.GeneratorTests;

/// <summary>Verifies the default-formatting local is declared exactly when generated code reads it.</summary>
public sealed class FormattingLocalGenerationTests
{
    /// <summary>The hint name of the generated client.</summary>
    private const string GeneratedClientHintName = "IGeneratedClient.g.cs";

    /// <summary>The name of the default-formatting local.</summary>
    private const string FormattingLocal = "refitUseDefaultFormatting";

    /// <summary>The model declarations shared by every test.</summary>
    private const string Declarations =
        """
        using System.Threading.Tasks;
        using Refit;

        namespace RefitGeneratorTest;

        public class Empty
        {
        }

        public class Inner
        {
            public int Id { get; set; }
        }

        public class Holder
        {
            public Inner Inner { get; set; }
        }

        public class EmptyNested
        {
            public Empty Nothing { get; set; }
        }

        """;

    /// <summary>Verifies each method declares the local only when its values read it.</summary>
    /// <param name="method">The Refit method declaration under test.</param>
    /// <param name="readsLocal">Whether generated code branches on the default-formatting local.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("[Get(\"/q\")] Task Get(EmptyNested query);", false)]
    [Arguments("[Get(\"/files/{**path}\")] Task Get(string path);", true)]
    [Arguments("[Get(\"/h/{holder.Inner.Id}\")] Task Get(Holder holder);", false)]
    [Arguments("[Get(\"/h/{holder.Inner.Id}\")] Task Get(Holder holder, int page);", true)]
    public async Task LocalIsDeclaredOnlyWhenRead(string method, bool readsLocal)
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
        await Assert.That(result.GeneratedSources[GeneratedClientHintName].Contains(FormattingLocal, StringComparison.Ordinal))
            .IsEqualTo(readsLocal);
    }
}
