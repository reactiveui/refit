// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Refit.Generator;

/// <summary>Parses candidate interfaces and methods into the models used to generate Refit stubs.</summary>
/// <content>Body and form-field parsing for the Refit source generator.</content>
internal static class RequestBodyParsing
{
    /// <summary>The deepest nesting of object values flattened at compile time; a deeper graph keeps the run-time path.</summary>
    internal const int MaxFormNestingDepth = 6;

    /// <summary>Builds the compile-time form field descriptors for a URL-encoded body type, flattening nested objects,
    /// dictionaries and collections wherever their declared types are known.</summary>
    /// <param name="bodyType">The declared body type.</param>
    /// <param name="context">The interface generation context, used to classify value rendering.</param>
    /// <returns>The field descriptors, or <see langword="null"/> when the type or one of its values has no declared shape
    /// (an <c>object</c>, an interface, a recursive type or a graph nested deeper than <see cref="MaxFormNestingDepth"/>).</returns>
    internal static FormFieldModel[]? TryBuildFormFields(
        ITypeSymbol bodyType,
        in InterfaceGenerationContext context) =>
        IsFormFieldEligibleType(bodyType) ? TryBuildObjectFields(bodyType, [bodyType], context) : null;

    /// <summary>Builds the descriptors of an object's readable public properties, derived members first.</summary>
    /// <param name="type">The object type, a concrete class or struct.</param>
    /// <param name="path">The object types being flattened above this one, guarding against recursive types.</param>
    /// <param name="context">The interface generation context.</param>
    /// <returns>The field descriptors, or <see langword="null"/> when a property has no declared shape.</returns>
    internal static FormFieldModel[]? TryBuildObjectFields(
        ITypeSymbol type,
        List<ITypeSymbol> path,
        in InterfaceGenerationContext context)
    {
        List<FormFieldModel> fields = [];
        HashSet<string> seen = [with(StringComparer.Ordinal)];

        // type is a concrete class/struct here (interfaces and the like are excluded upstream), so its base
        // chain reaches System.Object, where the loop stops.
        for (ITypeSymbol? current = type;
             current is not null && current.SpecialType != SpecialType.System_Object;
             current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                // seen.Add still runs only for a readable property: || short-circuits the same way && did.
                if (member is not IPropertySymbol property || !IsReadableFormProperty(property) || !seen.Add(property.Name))
                {
                    continue;
                }

                // The generated code reads each property by name, so a metadata name that is not a C# identifier sends
                // the body to the run-time form map rather than into generated syntax.
                if (!SyntaxFacts.IsValidIdentifier(property.Name))
                {
                    return null;
                }

                if (TryBuildFormFieldModel(property, path, context) is not { } field)
                {
                    return null;
                }

                fields.Add(field);
            }
        }

        return [.. fields];
    }

    /// <summary>Builds the shape of one form value: a scalar, a collection, a dictionary or a nested object.</summary>
    /// <param name="type">The declared value type.</param>
    /// <param name="format">The value format to render with, or <see langword="null"/>.</param>
    /// <param name="path">The object types being flattened above this value.</param>
    /// <param name="context">The interface generation context.</param>
    /// <returns>The value shape, or <see langword="null"/> when the declared type has no usable shape.</returns>
    internal static FormValueNode? TryBuildFormValueNode(
        ITypeSymbol type,
        string? format,
        List<ITypeSymbol> path,
        in InterfaceGenerationContext context)
    {
        var formattable = context.Symbols.FormattableSymbol;
        var canBeNull = QueryParameterParsing.CanElementBeNull(type);
        var isNullableValueType = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
        var underlying = isNullableValueType ? ((INamedTypeSymbol)type).TypeArguments[0] : type;

        if (RequestParameterKindParsing.IsSimpleType(underlying, formattable))
        {
            return new(
                FormValueKind.Scalar,
                canBeNull,
                isNullableValueType,
                QueryParameterParsing.BuildValueFormat(type, QueryParameterParsing.NormalizeFormat(format), formattable, context),
                false,
                null,
                null);
        }

        if (TryGetFormDictionaryTypes(underlying, out var keyType, out var valueType))
        {
            return RequestParameterKindParsing.IsSimpleType(keyType, formattable)
                   && TryBuildFormValueNode(valueType, null, path, context) is { } valueNode
                ? new(FormValueKind.Dictionary, canBeNull, isNullableValueType, null, false, valueNode, null)
                : null;
        }

        if (TryGetFormCollectionElementType(underlying, out var elementType))
        {
            var elementFormat = elementType is not null && RequestParameterKindParsing.IsSimpleType(elementType, formattable)
                ? QueryParameterParsing.BuildValueFormat(elementType, QueryParameterParsing.NormalizeFormat(format), formattable, context)
                : null;
            return new(
                FormValueKind.Collection,
                canBeNull,
                isNullableValueType,
                elementFormat,
                elementType is null || QueryParameterParsing.CanElementBeNull(elementType),
                null,
                null);
        }

        return TryBuildFormObjectNode(underlying, canBeNull, isNullableValueType, path, context);
    }

    /// <summary>Builds the shape of a nested object value.</summary>
    /// <param name="type">The non-nullable declared object type.</param>
    /// <param name="canBeNull">Whether the value can be <see langword="null"/>.</param>
    /// <param name="isNullableValueType">Whether the value is a <c>Nullable&lt;T&gt;</c>.</param>
    /// <param name="path">The object types being flattened above this value.</param>
    /// <param name="context">The interface generation context.</param>
    /// <returns>The object shape, or <see langword="null"/> when the type is recursive, too deep, inaccessible or has no declared shape.</returns>
    internal static FormValueNode? TryBuildFormObjectNode(
        ITypeSymbol type,
        bool canBeNull,
        bool isNullableValueType,
        List<ITypeSymbol> path,
        in InterfaceGenerationContext context)
    {
        if (!IsFormFieldEligibleType(type)
            || path.Count >= MaxFormNestingDepth
            || !IsAccessibleToGeneratedCode(type, context)
            || ContainsType(path, type))
        {
            return null;
        }

        path.Add(type);
        var fields = TryBuildObjectFields(type, path, context);
        path.RemoveAt(path.Count - 1);
        return fields is null
            ? null
            : new(
                FormValueKind.Object,
                canBeNull,
                isNullableValueType,
                null,
                false,
                null,
                fields,
                type.TypeKind == TypeKind.Class && !type.IsSealed ? AssemblyAliasQualification.QualifyType(type, context) : null);
    }

    /// <summary>Determines whether a type is already being flattened higher up the graph.</summary>
    /// <param name="path">The object types being flattened.</param>
    /// <param name="type">The type to look for.</param>
    /// <returns><see langword="true"/> when the type recurs.</returns>
    internal static bool ContainsType(List<ITypeSymbol> path, ITypeSymbol type)
    {
        foreach (var ancestor in path)
        {
            if (SymbolEqualityComparer.Default.Equals(ancestor, type))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether generated code in this compilation can name a type.</summary>
    /// <param name="type">The type to check.</param>
    /// <param name="context">The interface generation context.</param>
    /// <returns><see langword="true"/> when the type is visible to the generated client.</returns>
    internal static bool IsAccessibleToGeneratedCode(ITypeSymbol type, in InterfaceGenerationContext context) =>
        context.Symbols.Compilation is { } compilation
            ? compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)
            : type.DeclaredAccessibility == Accessibility.Public;

    /// <summary>Resolves the key and value types of a dictionary the run-time form map would treat as an <c>IDictionary</c>.</summary>
    /// <param name="type">The declared type.</param>
    /// <param name="keyType">Receives the key type.</param>
    /// <param name="valueType">Receives the value type.</param>
    /// <returns><see langword="true"/> for the generic dictionary interface or a type that also implements the non-generic <c>IDictionary</c>.</returns>
    internal static bool TryGetFormDictionaryTypes(
        ITypeSymbol type,
        [NotNullWhen(true)] out ITypeSymbol? keyType,
        [NotNullWhen(true)] out ITypeSymbol? valueType)
    {
        if (!QueryObjectPropertyParsing.TryGetDictionaryTypes(type, out keyType, out valueType))
        {
            return false;
        }

        if (QueryObjectPropertyParsing.IsGenericDictionaryInterface(type))
        {
            return true;
        }

        foreach (var contract in type.AllInterfaces)
        {
            if (contract is { Name: "IDictionary", Arity: 0, ContainingNamespace.Name: "Collections" })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Resolves the element type of a collection value, or reports one with no declared element type.</summary>
    /// <param name="type">The declared type.</param>
    /// <param name="elementType">Receives the element type, or <see langword="null"/> when elements are only known as <see cref="object"/>.</param>
    /// <returns><see langword="true"/> when the type is an enumerable the run-time form map would join or repeat.</returns>
    internal static bool TryGetFormCollectionElementType(
        ITypeSymbol type,
        [NotNullWhen(true)] out ITypeSymbol? elementType)
    {
        if (QueryParameterParsing.TryGetEnumerableElementType(type, out elementType))
        {
            return true;
        }

        elementType = null;
        return type.SpecialType == SpecialType.System_Collections_IEnumerable || ImplementsEnumerable(type);
    }

    /// <summary>Determines whether a property contributes a readable public instance form field.</summary>
    /// <param name="property">The property to inspect.</param>
    /// <returns><see langword="true"/> when the property is read through a public instance getter.</returns>
    internal static bool IsReadableFormProperty(IPropertySymbol property) =>
        !property.IsStatic
        && !property.IsIndexer
        && property.DeclaredAccessibility == Accessibility.Public
        && property.GetMethod is { DeclaredAccessibility: Accessibility.Public };

    /// <summary>Determines whether a body type can be flattened to form fields without reflection.</summary>
    /// <param name="type">The declared body type.</param>
    /// <returns><see langword="true"/> when descriptor-based flattening matches the reflection path.</returns>
    internal static bool IsFormFieldEligibleType(ITypeSymbol type) =>
        type.TypeKind != TypeKind.Interface
        && type.TypeKind != TypeKind.TypeParameter
        && type.TypeKind != TypeKind.Dynamic
        && type.TypeKind != TypeKind.Array
        && type.TypeKind != TypeKind.Pointer
        && type.TypeKind != TypeKind.Error
        && type.SpecialType != SpecialType.System_String
        && type.SpecialType != SpecialType.System_Object
        && type is not INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }
        && !ImplementsEnumerable(type);

    /// <summary>Determines whether a type implements the non-generic <see cref="System.Collections.IEnumerable"/>.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> when the type is enumerable.</returns>
    internal static bool ImplementsEnumerable(
        ITypeSymbol type)
    {
        // The only caller (IsFormFieldEligibleType) already excludes interface types, so type is never the
        // System.Collections.IEnumerable interface itself; a concrete enumerable always exposes it through AllInterfaces.
        foreach (var contract in type.AllInterfaces)
        {
            if (contract.SpecialType == SpecialType.System_Collections_IEnumerable)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Builds the form field descriptor for one property.</summary>
    /// <param name="property">The property to describe.</param>
    /// <param name="path">The object types being flattened above this property.</param>
    /// <param name="context">The interface generation context, used to classify value rendering.</param>
    /// <returns>The field descriptor, or <see langword="null"/> when the property's declared type has no usable shape.</returns>
    internal static FormFieldModel? TryBuildFormFieldModel(
        IPropertySymbol property,
        List<ITypeSymbol> path,
        in InterfaceGenerationContext context)
    {
        var attributes = ReadFormPropertyAttributes(property);
        var query = attributes.Query;

        // A scalar property (string/bool/IFormattable, matching the query fast path) is rendered straight-line from its
        // ValueFormat; any other shape carries a node that describes how its children flatten.
        InlineValueFormatModel? valueFormat = null;
        FormValueNode? node = null;
        if (RequestParameterKindParsing.IsSimpleType(property.Type, context.Symbols.FormattableSymbol))
        {
            valueFormat = QueryParameterParsing.BuildValueFormat(
                property.Type,
                QueryParameterParsing.NormalizeFormat(query.Format),
                context.Symbols.FormattableSymbol,
                context);
        }
        else if ((node = TryBuildFormValueNode(property.Type, query.Format, path, context)) is null)
        {
            return null;
        }

        var prefixSegment = string.IsNullOrWhiteSpace(query.Prefix) ? null : query.Prefix + query.Delimiter;
        return new(
            property.Name,
            attributes.Alias ?? query.Name,
            prefixSegment,
            query.Format,
            query.CollectionFormatValue,
            query.SerializeNull,
            QueryParameterParsing.CanElementBeNull(property.Type),
            valueFormat,
            attributes.Json,
            attributes.Newtonsoft,
            attributes.Xml,
            node,
            query.Delimiter);
    }

    /// <summary>Reads the form-relevant naming and query attributes from a body property.</summary>
    /// <param name="property">The property to inspect.</param>
    /// <returns>The alias, serializer-specific names and query data.</returns>
    internal static FormPropertyAttributes ReadFormPropertyAttributes(IPropertySymbol property)
    {
        string? alias = null;
        string? json = null;
        string? newtonsoft = null;
        string? xmlElement = null;
        string? xmlAttribute = null;
        var query = default(QueryFormData);

        foreach (var attribute in property.GetAttributes())
        {
            switch (attribute.AttributeClass?.ToDisplayString())
            {
                case "Refit.AliasAsAttribute":
                {
                    alias = GetFirstStringArgument(attribute);
                    break;
                }

                case "System.Text.Json.Serialization.JsonPropertyNameAttribute":
                {
                    json = GetFirstStringArgument(attribute);
                    break;
                }

                case "Newtonsoft.Json.JsonPropertyAttribute":
                {
                    newtonsoft = ReadAttributeName(attribute, "PropertyName", null);
                    break;
                }

                case "System.Xml.Serialization.XmlElementAttribute":
                {
                    // An unnamed [XmlElement] reports an empty ElementName, which the reflection path returns as the name.
                    xmlElement = ReadAttributeName(attribute, "ElementName", string.Empty);
                    break;
                }

                case "System.Xml.Serialization.XmlAttributeAttribute":
                {
                    xmlAttribute = ReadAttributeName(attribute, "AttributeName", string.Empty);
                    break;
                }

                case "Refit.QueryAttribute":
                {
                    query = ParseFormQueryAttribute(attribute);
                    break;
                }
            }
        }

        return new(alias, json, newtonsoft, xmlElement ?? xmlAttribute, query);
    }

    /// <summary>Reads an attribute's name from its first string argument or a named argument.</summary>
    /// <param name="attribute">The attribute to inspect.</param>
    /// <param name="namedArgument">The named argument that can carry the name.</param>
    /// <param name="whenMissing">The value to return when the attribute carries no name.</param>
    /// <returns>The attribute's name, or <paramref name="whenMissing"/>.</returns>
    internal static string? ReadAttributeName(AttributeData attribute, string namedArgument, string? whenMissing) =>
        GetFirstStringArgument(attribute) ?? GetNamedStringArgument(attribute, namedArgument) ?? whenMissing;

    /// <summary>Reads a named string argument from an attribute.</summary>
    /// <param name="attribute">The attribute to inspect.</param>
    /// <param name="name">The named argument to read.</param>
    /// <returns>The string value, or <see langword="null"/> when the argument is absent.</returns>
    internal static string? GetNamedStringArgument(
        AttributeData attribute,
        string name)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == name && argument.Value.Value is string value)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Reads the first string constructor argument from an attribute.</summary>
    /// <param name="attribute">The attribute to inspect.</param>
    /// <returns>The first string argument, or <see langword="null"/>.</returns>
    internal static string? GetFirstStringArgument(
        AttributeData attribute)
    {
        foreach (var argument in attribute.ConstructorArguments)
        {
            if (argument.Value is string value)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Parses the form-relevant members of a <c>[Query]</c> attribute applied to a property.</summary>
    /// <param name="attribute">The query attribute data.</param>
    /// <returns>The parsed form query data.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static QueryFormData ParseFormQueryAttribute(AttributeData attribute) =>
        ApplyQueryNamedArguments(attribute, ParseQueryConstructorArguments(attribute));

    /// <summary>Parses the constructor arguments of a <c>[Query]</c> attribute.</summary>
    /// <param name="attribute">The query attribute data.</param>
    /// <returns>The form query data carried by the constructor arguments.</returns>
    internal static QueryFormData ParseQueryConstructorArguments(
        AttributeData attribute)
    {
        var delimiter = ".";
        string? prefix = null;
        string? format = null;
        int? collectionFormatValue = null;
        var stringArguments = 0;

        foreach (var argument in attribute.ConstructorArguments)
        {
            // The only enum-typed constructor argument a [Query] attribute accepts is CollectionFormat.
            if (argument is { Kind: TypedConstantKind.Enum, Value: int enumValue })
            {
                collectionFormatValue = enumValue;
            }
            else if (argument.Value is string stringValue)
            {
                if (stringArguments == 0)
                {
                    delimiter = stringValue;
                }
                else if (stringArguments == 1)
                {
                    prefix = stringValue;
                }
                else
                {
                    format = stringValue;
                }

                stringArguments++;
            }
        }

        return new(delimiter, prefix, format, collectionFormatValue, false, false, null);
    }

    /// <summary>Applies the named arguments of a <c>[Query]</c> attribute over constructor-supplied data.</summary>
    /// <param name="attribute">The query attribute data.</param>
    /// <param name="data">The data parsed from constructor arguments.</param>
    /// <returns>The form query data with named arguments applied.</returns>
    internal static QueryFormData ApplyQueryNamedArguments(
        AttributeData attribute,
        QueryFormData data)
    {
        foreach (var named in attribute.NamedArguments)
        {
            if (named.Key == "Name" && named.Value.Value is string nameValue)
            {
                data = data with { Name = nameValue };
            }
            else if (named.Key == "Format" && named.Value.Value is string formatValue)
            {
                data = data with { Format = formatValue };
            }
            else if (named is { Key: "CollectionFormat", Value.Value: int collectionFormat })
            {
                data = data with { CollectionFormatValue = collectionFormat };
            }
            else if (named is { Key: "SerializeNull", Value.Value: bool serializeNull })
            {
                data = data with { SerializeNull = serializeNull };
            }
            else if (named is { Key: "TreatAsString", Value.Value: bool treatAsString })
            {
                data = data with { TreatAsString = treatAsString };
            }
        }

        return data;
    }

    /// <summary>Parses the constructor-supplied data from a body attribute.</summary>
    /// <param name = "attribute">The attribute data.</param>
    /// <returns>The parsed body serialization and buffering data.</returns>
    internal static BodyAttributeInfo ParseBodyAttribute(
        AttributeData attribute)
    {
        var serializationMethod = "Default";
        bool? buffered = null;

        foreach (var argument in attribute.ConstructorArguments)
        {
            if (TryGetBodySerializationMethodName(argument, out var methodName))
            {
                serializationMethod = methodName;
                continue;
            }

            if (RequestParameterParsingHelpers.TryGetBodyBufferedValue(argument, out var boolValue))
            {
                buffered = boolValue;
            }
        }

        var compression = "Default";
        var compressionLevel = "Optimal";

        foreach (var named in attribute.NamedArguments)
        {
            // Both arguments are enum-typed, so anything else is a value the compiler already rejected; leave the
            // defaults in place rather than reading a constant that is not there.
            if (named.Value.Kind != TypedConstantKind.Enum)
            {
                continue;
            }

            if (named is { Key: "Compression", Value.Value: int compressionValue })
            {
                compression = RequestParameterParsingHelpers.GetRequestCompressionName(compressionValue);
            }
            else if (named is { Key: "CompressionLevel", Value.Value: int levelValue })
            {
                compressionLevel = RequestParameterParsingHelpers.GetCompressionLevelName(levelValue);
            }
        }

        var bufferMode = buffered switch
        {
            true => BodyBufferMode.Buffered,
            false => BodyBufferMode.Streaming,
            _ => BodyBufferMode.Settings
        };

        return new(serializationMethod, bufferMode, compression, compressionLevel);
    }

    /// <summary>Tries to parse a body serialization method constructor argument.</summary>
    /// <param name="argument">The constructor argument.</param>
    /// <param name="methodName">Receives the enum member name.</param>
    /// <returns><see langword="true"/> when the argument is a body serialization method.</returns>
    internal static bool TryGetBodySerializationMethodName(
        in TypedConstant argument,
        out string methodName)
    {
        // The only enum-typed constructor argument a [Body] attribute accepts is BodySerializationMethod.
        if (argument is { Kind: TypedConstantKind.Enum, Value: int enumValue })
        {
            methodName = RequestParameterParsingHelpers.GetBodySerializationMethodName(enumValue);
            return true;
        }

        methodName = string.Empty;
        return false;
    }

    /// <summary>Parsed body attribute data.</summary>
    /// <param name="SerializationMethod">The body serialization method name.</param>
    /// <param name="BufferMode">The body buffering mode.</param>
    /// <param name="Compression">The <c>RequestCompression</c> member name the body declared.</param>
    /// <param name="CompressionLevel">The <c>CompressionLevel</c> member name the body declared.</param>
    internal readonly record struct BodyAttributeInfo(
        string SerializationMethod,
        BodyBufferMode BufferMode,
        string Compression,
        string CompressionLevel);

    /// <summary>Form-relevant data parsed from a <c>[Query]</c> attribute on a parameter or body property.</summary>
    /// <param name = "Delimiter">The delimiter combined with the prefix, or <see langword="null"/> when no
    /// <c>[Query]</c> attribute was present. An explicitly supplied empty delimiter is preserved as
    /// <see cref = "string.Empty"/> and must not be confused with the absent case.</param>
    /// <param name = "Prefix">The field name prefix, if any.</param>
    /// <param name = "Format">The value format, if any.</param>
    /// <param name = "CollectionFormatValue">The explicit collection format value, if any.</param>
    /// <param name = "SerializeNull">Whether null values are serialized as empty fields.</param>
    /// <param name = "TreatAsString">Whether the raw value is stringified via <c>ToString()</c> before formatting.</param>
    /// <param name = "Name">The explicit query or form name, or null to keep the existing name.</param>
    internal readonly record struct QueryFormData(
        string? Delimiter,
        string? Prefix,
        string? Format,
        int? CollectionFormatValue,
        bool SerializeNull,
        bool TreatAsString,
        string? Name);
}
