// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Microsoft.CodeAnalysis;

namespace Refit.GeneratorTests;

/// <summary>Looks up symbols that a test's compilation is known to contain.</summary>
internal static class CompilationTestExtensions
{
    /// <summary>Extensions on a test compilation.</summary>
    /// <param name="compilation">The compilation to search.</param>
    extension(Compilation compilation)
    {
        /// <summary>Gets a type that the compilation declares or references.</summary>
        /// <param name="metadataName">The type's metadata name.</param>
        /// <returns>The type symbol.</returns>
        /// <exception cref="InvalidOperationException">The compilation has no such type.</exception>
        internal INamedTypeSymbol RequireType(string metadataName) =>
            compilation.GetTypeByMetadataName(metadataName)
            ?? throw new InvalidOperationException($"The test compilation has no type named '{metadataName}'.");
    }
}
