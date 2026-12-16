// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Refit.Generator;

/// <summary>Remembers the whole-tree scans that every candidate in one syntax tree would otherwise repeat.</summary>
/// <remarks>
/// Keyed weakly on the semantic model, so an entry lives and dies with its compilation. A result is a pure function
/// of the model, so a lost race or a cache miss only repeats a scan; it never changes an answer.
/// </remarks>
internal sealed class SyntaxTreeScanMemo
{
    /// <summary>The memo for each semantic model.</summary>
    private static readonly ConditionalWeakTable<SemanticModel, SyntaxTreeScanMemo> Memos = new();

    /// <summary>The creation callback, cached so the lookup does not allocate a delegate.</summary>
    private static readonly ConditionalWeakTable<SemanticModel, SyntaxTreeScanMemo>.CreateValueCallback Create =
        static _ => new();

    /// <summary>The first directly declared, discoverable Refit method in the tree.</summary>
    private MethodDeclarationSyntax? _firstRefitMethod;

    /// <summary>Whether <see cref="_firstRefitMethod"/> has been computed.</summary>
    private volatile bool _hasFirstRefitMethod;

    /// <summary>The first interface with a base list and Refit methods in the tree.</summary>
    private InterfaceDeclarationSyntax? _firstInheritedCandidate;

    /// <summary>Whether <see cref="_firstInheritedCandidate"/> has been computed.</summary>
    private volatile bool _hasFirstInheritedCandidate;

    /// <summary>Gets the memo for a semantic model.</summary>
    /// <param name="semanticModel">The syntax transform's semantic model.</param>
    /// <returns>The memo shared by every transform that uses the model.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static SyntaxTreeScanMemo For(SemanticModel semanticModel) => Memos.GetValue(semanticModel, Create);

    /// <summary>Reads the remembered first Refit method.</summary>
    /// <param name="method">The method when it has been computed; null for a tree without one.</param>
    /// <returns>Whether the scan has already run.</returns>
    internal bool TryGetFirstRefitMethod(out MethodDeclarationSyntax? method)
    {
        // The volatile flag is read first so the field read cannot see a stale value.
        if (!_hasFirstRefitMethod)
        {
            method = null;
            return false;
        }

        method = _firstRefitMethod;
        return true;
    }

    /// <summary>Remembers the first Refit method.</summary>
    /// <param name="method">The method, or null for a tree without one.</param>
    internal void SetFirstRefitMethod(MethodDeclarationSyntax? method)
    {
        _firstRefitMethod = method;
        _hasFirstRefitMethod = true;
    }

    /// <summary>Reads the remembered first inherited candidate.</summary>
    /// <param name="candidate">The candidate when it has been computed; null for a tree without one.</param>
    /// <returns>Whether the scan has already run.</returns>
    internal bool TryGetFirstInheritedCandidate(out InterfaceDeclarationSyntax? candidate)
    {
        if (!_hasFirstInheritedCandidate)
        {
            candidate = null;
            return false;
        }

        candidate = _firstInheritedCandidate;
        return true;
    }

    /// <summary>Remembers the first inherited candidate.</summary>
    /// <param name="candidate">The candidate, or null for a tree without one.</param>
    internal void SetFirstInheritedCandidate(InterfaceDeclarationSyntax? candidate)
    {
        _firstInheritedCandidate = candidate;
        _hasFirstInheritedCandidate = true;
    }
}
