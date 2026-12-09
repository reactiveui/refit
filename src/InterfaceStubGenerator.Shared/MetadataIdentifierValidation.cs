// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Refit.Generator;

/// <summary>Finds names the generator would write into C# source that are not valid C# identifiers.</summary>
/// <remarks>
/// Names declared in source are always valid, but ECMA-335 metadata in a referenced assembly can hold any string.
/// The generator writes member, parameter and type names straight into the generated client, so one crafted name
/// could end the intended construct and inject code into the consumer's build. An interface with such a name gets
/// no generated client instead.
/// </remarks>
internal static class MetadataIdentifierValidation
{
    /// <summary>Finds the first name on an interface, or on an interface it inherits, that is not a valid identifier.</summary>
    /// <param name="interfaceSymbol">The Refit interface the client would be generated for.</param>
    /// <returns>The invalid name, or <see langword="null"/> when every name is valid.</returns>
    internal static string? FindInvalidIdentifier(INamedTypeSymbol interfaceSymbol)
    {
        var invalid = FindInvalidInInterface(interfaceSymbol);
        foreach (var implemented in interfaceSymbol.AllInterfaces)
        {
            invalid ??= FindInvalidInInterface(implemented);
        }

        return invalid;
    }

    /// <summary>Finds an invalid name in one interface's own name, type parameters and members.</summary>
    /// <param name="interfaceSymbol">The interface.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    private static string? FindInvalidInInterface(INamedTypeSymbol interfaceSymbol)
    {
        if (FindInvalidInType(interfaceSymbol) is { } invalid)
        {
            return invalid;
        }

        foreach (var member in interfaceSymbol.GetMembers())
        {
            var memberInvalid = member switch
            {
                IMethodSymbol { MethodKind: MethodKind.Ordinary } method => FindInvalidInMethod(method),
                IPropertySymbol property => FindInvalidInProperty(property),
                _ => null,
            };

            if (memberInvalid is not null)
            {
                return memberInvalid;
            }
        }

        return null;
    }

    /// <summary>Finds an invalid name in a method's name, type parameters, return type and parameters.</summary>
    /// <param name="method">The method.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    private static string? FindInvalidInMethod(IMethodSymbol method) =>
        !SyntaxFacts.IsValidIdentifier(method.Name)
            ? method.Name
            : FindInvalidTypeParameter(method.TypeParameters) ?? FindInvalidInType(method.ReturnType) ?? FindInvalidParameter(method.Parameters);

    /// <summary>Finds an invalid name in a property's name, type and indexer parameters.</summary>
    /// <param name="property">The property.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    /// <remarks>An indexer's metadata name is never written out, because the generator emits <c>this[...]</c> for it.</remarks>
    private static string? FindInvalidInProperty(IPropertySymbol property) =>
        !property.IsIndexer && !SyntaxFacts.IsValidIdentifier(property.Name)
            ? property.Name
            : FindInvalidInType(property.Type) ?? FindInvalidParameter(property.Parameters);

    /// <summary>Finds an invalid parameter name or parameter type.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    private static string? FindInvalidParameter(ImmutableArray<IParameterSymbol> parameters)
    {
        foreach (var parameter in parameters)
        {
            if (!SyntaxFacts.IsValidIdentifier(parameter.Name))
            {
                return parameter.Name;
            }

            if (FindInvalidInType(parameter.Type) is { } invalid)
            {
                return invalid;
            }
        }

        return null;
    }

    /// <summary>Finds an invalid type parameter name.</summary>
    /// <param name="typeParameters">The type parameters.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    private static string? FindInvalidTypeParameter(ImmutableArray<ITypeParameterSymbol> typeParameters)
    {
        foreach (var typeParameter in typeParameters)
        {
            if (!SyntaxFacts.IsValidIdentifier(typeParameter.Name))
            {
                return typeParameter.Name;
            }
        }

        return null;
    }

    /// <summary>Finds an invalid name in a type as the generator writes it: its namespace, containing types, own name and type arguments.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    private static string? FindInvalidInType(ITypeSymbol type) =>
        type switch
        {
            IArrayTypeSymbol array => FindInvalidInType(array.ElementType),
            IPointerTypeSymbol pointer => FindInvalidInType(pointer.PointedAtType),
            ITypeParameterSymbol typeParameter => SyntaxFacts.IsValidIdentifier(typeParameter.Name) ? null : typeParameter.Name,
            INamedTypeSymbol named => FindInvalidInNamedType(named),
            _ => null,
        };

    /// <summary>Finds an invalid name in a named type and everything that qualifies it.</summary>
    /// <param name="named">The named type.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    private static string? FindInvalidInNamedType(INamedTypeSymbol named)
    {
        // An unresolved type has no usable name yet; the compiler already reports it, and the code being typed is
        // not a crafted assembly.
        if (named.TypeKind == TypeKind.Error)
        {
            return null;
        }

        if (!SyntaxFacts.IsValidIdentifier(named.Name))
        {
            return named.Name;
        }

        // Tuple element names come from a metadata attribute and are written into the generated signature.
        if (named.IsTupleType && FindInvalidTupleElement(named.TupleElements) is { } invalidElement)
        {
            return invalidElement;
        }

        foreach (var typeArgument in named.TypeArguments)
        {
            if (FindInvalidInType(typeArgument) is { } invalid)
            {
                return invalid;
            }
        }

        return named.ContainingType is { } containingType
            ? FindInvalidInNamedType(containingType)
            : FindInvalidNamespace(named.ContainingNamespace);
    }

    /// <summary>Finds an invalid tuple element name.</summary>
    /// <param name="elements">The tuple elements.</param>
    /// <returns>The invalid name, or <see langword="null"/>.</returns>
    private static string? FindInvalidTupleElement(ImmutableArray<IFieldSymbol> elements)
    {
        foreach (var element in elements)
        {
            if (!SyntaxFacts.IsValidIdentifier(element.Name))
            {
                return element.Name;
            }
        }

        return null;
    }

    /// <summary>Finds an invalid segment in a namespace and its parents.</summary>
    /// <param name="ns">The namespace, or <see langword="null"/>.</param>
    /// <returns>The invalid segment, or <see langword="null"/>.</returns>
    private static string? FindInvalidNamespace(INamespaceSymbol? ns)
    {
        for (var current = ns; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
        {
            if (!SyntaxFacts.IsValidIdentifier(current.Name))
            {
                return current.Name;
            }
        }

        return null;
    }
}
