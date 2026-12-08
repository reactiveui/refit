// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Refit.Generator;

namespace Refit.Analyzers.Tests;

/// <summary>White-box tests for choosing the source location of a fallback diagnostic.</summary>
public sealed class FallbackExplanationLocateTests
{
    /// <summary>The core library file name used to resolve framework types.</summary>
    private const string CoreLibraryFileName = "System.Private.CoreLib.dll";

    /// <summary>Verifies a method-level fallback with no attribute is reported on the method.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingAttributeFallsBackToTheMethodLocation()
    {
        var (_, method) = await CreateMethodAsync();

        var location = FallbackExplanation.Locate(
            method,
            InlineFallback.ForMethod(InlineFallbackReason.UnreadableHttpMethod),
            null);

        await Assert.That(location).IsEqualTo(method.Locations[0]);
    }

    /// <summary>Verifies an attribute with no source syntax is reported on the method.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AttributeWithoutSyntaxFallsBackToTheMethodLocation()
    {
        var (compilation, method) = await CreateMethodAsync();
        var dateTime = await Assert.That(compilation.GetTypeByMetadataName("System.DateTime")).IsNotNull();
        var metadataAttribute = dateTime.GetAttributes()[0];

        var location = FallbackExplanation.Locate(
            method,
            InlineFallback.ForMethod(InlineFallbackReason.UnsupportedPathTemplate),
            metadataAttribute);

        await Assert.That(location).IsEqualTo(method.Locations[0]);
    }

    /// <summary>Verifies an attribute with source syntax is reported on the attribute itself.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AttributeWithSyntaxIsReportedOnTheAttribute()
    {
        var compilation = CSharpCompilation.Create(
            "LocateTests",
            [CSharpSyntaxTree.ParseText("interface I { [System.Obsolete] void M(); }")],
            [MetadataReference.CreateFromFile(FindCoreLibrary())]);
        var type = await Assert.That(compilation.GetTypeByMetadataName("I")).IsNotNull();
        var method = (IMethodSymbol)type.GetMembers("M")[0];
        var attribute = method.GetAttributes()[0];

        var location = FallbackExplanation.Locate(
            method,
            InlineFallback.ForMethod(InlineFallbackReason.UnreadableHttpMethod),
            attribute);

        var syntaxReference = await Assert.That(attribute.ApplicationSyntaxReference).IsNotNull();
        var attributeSyntax = await syntaxReference.GetSyntaxAsync();

        await Assert.That(location).IsEqualTo(attributeSyntax.GetLocation());
    }

    /// <summary>Compiles an interface with one method.</summary>
    /// <returns>The compilation and the method symbol.</returns>
    private static async Task<(CSharpCompilation Compilation, IMethodSymbol Method)> CreateMethodAsync()
    {
        var compilation = CSharpCompilation.Create(
            "LocateTests",
            [CSharpSyntaxTree.ParseText("interface I { void M(); }")],
            [MetadataReference.CreateFromFile(FindCoreLibrary())]);
        var type = await Assert.That(compilation.GetTypeByMetadataName("I")).IsNotNull();
        var method = (IMethodSymbol)type.GetMembers("M")[0];
        return (compilation, method);
    }

    /// <summary>Finds the core library the test runtime loaded.</summary>
    /// <returns>The core library's path.</returns>
    /// <exception cref="InvalidOperationException">The runtime does not list a core library.</exception>
    private static string FindCoreLibrary()
    {
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string trusted)
        {
            throw new InvalidOperationException("The runtime lists no trusted platform assemblies.");
        }

        foreach (var path in trusted.Split(Path.PathSeparator))
        {
            if (path.EndsWith(CoreLibraryFileName, StringComparison.Ordinal))
            {
                return path;
            }
        }

        throw new InvalidOperationException("The core library was not found.");
    }
}
