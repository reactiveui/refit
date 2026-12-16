// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Refit.Generator;

/// <summary>Parses candidate interfaces and methods into the models used to generate Refit stubs.</summary>
/// <content>Classifies a single request parameter into its specific kind, model, and supporting type predicates.</content>
internal static class RequestParameterKindParsing
{
    /// <summary>Determines whether a type is, or is constructed over, a generic type parameter.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> when the type references a type parameter.</returns>
    internal static bool ReferencesTypeParameter(
        ITypeSymbol type)
    {
        switch (type)
        {
            case ITypeParameterSymbol:
                return true;
            case IArrayTypeSymbol array:
                return ReferencesTypeParameter(array.ElementType);
            case INamedTypeSymbol named:
                {
                    foreach (var argument in named.TypeArguments)
                    {
                        if (ReferencesTypeParameter(argument))
                        {
                            return true;
                        }
                    }

                    return false;
                }

            default:
                return false;
        }
    }

    /// <summary>Determines whether a parameter type renders to a URL scalar and is eligible for inline path formatting.</summary>
    /// <param name="type">The parameter type to classify.</param>
    /// <param name="formattableSymbol">The resolved <c>System.IFormattable</c> symbol, or null when unavailable.</param>
    /// <returns><see langword="true"/> when the type is a simple scalar type supported by inline path formatting.</returns>
    internal static bool IsSimpleType(
        ITypeSymbol type,
        INamedTypeSymbol? formattableSymbol)
    {
        // A path value is emitted as UrlParameterFormatter.Format(value, provider, typeof(T)) - the same call the
        // reflection path uses - so any type the formatter can render round-trips identically. That is exactly the
        // set of IFormattable types (which is also what makes [Query(Format = ...)] and invariant culture work),
        // plus string and bool, which are scalars but not IFormattable. Collections, arrays and DTOs are excluded
        // and fall back to reflection. Matching on the resolved IFormattable symbol avoids per-parameter name-string
        // allocations and automatically covers future BCL scalars.
        var underlyingType = GetUnderlyingType(type);

        static ITypeSymbol GetUnderlyingType(ITypeSymbol type) =>
            type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                ? nullable.TypeArguments[0]
                : type;

        // The built-in value-type scalars occupy a contiguous SpecialType block - System_Boolean (bool, char,
        // every integer width, decimal, float, double) through System_Double - so a range check covers them all
        // in one comparison. string and DateTime sit just outside that block.
        static bool IsScalarSpecialType(SpecialType specialType) =>
            specialType is >= SpecialType.System_Boolean and <= SpecialType.System_Double
            || specialType == SpecialType.System_String
            || specialType == SpecialType.System_DateTime;

        // A null interfaceSymbol (System.IFormattable unresolved) simply matches nothing and falls back.
        static bool ImplementsInterface(
            ITypeSymbol type,
            INamedTypeSymbol? interfaceSymbol)
        {
            foreach (var implemented in type.AllInterfaces)
            {
                if (SymbolEqualityComparer.Default.Equals(implemented, interfaceSymbol))
                {
                    return true;
                }
            }

            return false;
        }

        // Built-in scalars resolve from SpecialType alone (a jump table, no interface walk); everything else that
        // renders to a URL scalar - enums, Guid, DateTimeOffset, DateOnly, TimeOnly, TimeSpan, BigInteger,
        // Int128/UInt128, Half - implements IFormattable.
        return IsScalarSpecialType(underlyingType.SpecialType)
               || ImplementsInterface(
                   underlyingType,
                   formattableSymbol)
               || IsUri(underlyingType)
               || IsCultureInfo(underlyingType);
    }

    /// <summary>Determines whether a type is <see cref="Uri"/>.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> when the type is <see cref="Uri"/>.</returns>
    /// <remarks>
    /// The reflection request builder treats <see cref="Uri"/> as a query scalar rather than an object to flatten
    /// (its <c>ShouldReturn</c> check), even though it is not <see cref="IFormattable"/>. The default formatter renders
    /// it through <c>string.Format("{0}", value)</c>, which is <c>ToString()</c> for a non-formattable value, so the
    /// generated fast path matches exactly.
    /// </remarks>
    /// <remarks>The nested <c>System.Uri</c> namespace pattern's inner segments are only reached for a type literally
    /// named <c>Uri</c>, a shape the shared scalar fixtures never present, so the walk cannot be exercised end to end.</remarks>
    [ExcludeFromCodeCoverage]
    internal static bool IsUri(ITypeSymbol type) =>
        type is
        {
            Name: "Uri",
            ContainingNamespace.Name: RequestParsing.SystemNamespace,
            ContainingNamespace.ContainingNamespace.IsGlobalNamespace: true
        };

    /// <summary>Determines whether a type is <see cref="System.Globalization.CultureInfo"/> or derives from it.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> when the type is assignable to <see cref="System.Globalization.CultureInfo"/>.</returns>
    /// <remarks>
    /// Mirrors the reflection builder's <c>typeof(CultureInfo).IsAssignableFrom(type)</c>, so derived cultures are
    /// scalars too rather than objects whose public properties get flattened into the query string.
    /// </remarks>
    internal static bool IsCultureInfo(
        ITypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current is
                {
                    Name: "CultureInfo",
                    ContainingNamespace.Name: "Globalization",
                    ContainingNamespace.ContainingNamespace.Name: RequestParsing.SystemNamespace,
                    ContainingNamespace.ContainingNamespace.ContainingNamespace.IsGlobalNamespace: true
                })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether a type is <see cref="CancellationToken"/> or nullable <see cref="CancellationToken"/>.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> when the type is a cancellation token.</returns>
    internal static bool IsCancellationToken(
        ITypeSymbol type)
    {
        // Structural match instead of allocating a fully-qualified display string for every parameter.
        if (type is INamedTypeSymbol
            {
                OriginalDefinition.SpecialType: SpecialType.System_Nullable_T,
                TypeArguments: [var underlying]
            })
        {
            type = underlying;
        }

        return type is
        {
            Name: "CancellationToken",
            ContainingNamespace.Name: "Threading",
            ContainingNamespace.ContainingNamespace.Name: RequestParsing.SystemNamespace,
            ContainingNamespace.ContainingNamespace.ContainingNamespace.IsGlobalNamespace: true
        };
    }

    /// <summary>Determines whether a type is <c>System.Text.Json.Serialization.Metadata.JsonTypeInfo&lt;T&gt;</c>.</summary>
    /// <param name="type">The type to inspect.</param>
    /// <param name="target">Receives the type argument <c>T</c> the metadata describes.</param>
    /// <returns><see langword="true"/> when the type is a closed <c>JsonTypeInfo&lt;T&gt;</c>.</returns>
    internal static bool IsJsonTypeInfo(
        ITypeSymbol type,
        out ITypeSymbol target)
    {
        if (type is INamedTypeSymbol { Name: "JsonTypeInfo", TypeArguments: [var argument] } named
            && RequestParameterParsingHelpers.IsInNamespace(named, "System.Text.Json.Serialization.Metadata"))
        {
            target = argument;
            return true;
        }

        target = type;
        return false;
    }

    /// <summary>Finds the element type a JSON Lines body can be written with while keeping the element type.</summary>
    /// <param name="type">The declared body type.</param>
    /// <param name="isAsync">Receives whether the body is an asynchronous sequence.</param>
    /// <returns>
    /// The element type of an <c>IAsyncEnumerable&lt;T&gt;</c> body that is not also a synchronous sequence, or of an
    /// <c>IEnumerable&lt;T&gt;</c> body whose element type has no derived types; otherwise <see langword="null"/>.
    /// </returns>
    /// <remarks>
    /// An asynchronous sequence was never written one element per line, so it always takes the typed path. A
    /// synchronous sequence already is, with every element serialized as <see cref="object"/>. It takes the typed
    /// path only when its element type is a value type or sealed class, where serializing it as the declared type
    /// writes the same JSON. Any other element type keeps the untyped path; callers who want the declared type
    /// pass a <c>JsonLinesContent&lt;T&gt;</c> body.
    /// </remarks>
    internal static ITypeSymbol? FindJsonLinesElementType(
        ITypeSymbol type,
        out bool isAsync)
    {
        isAsync = false;
        if (type.SpecialType == SpecialType.System_String
            || type is ITypeParameterSymbol
            || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return null;
        }

        ITypeSymbol? asyncElement = null;
        ITypeSymbol? syncElement = null;
        var syncCount = 0;
        var asyncCount = 0;
        var implementsEnumerable = type.SpecialType == SpecialType.System_Collections_IEnumerable;
        ClassifySequenceInterface(type, ref asyncElement, ref asyncCount, ref syncElement, ref syncCount, ref implementsEnumerable);
        foreach (var implemented in type.AllInterfaces)
        {
            ClassifySequenceInterface(implemented, ref asyncElement, ref asyncCount, ref syncElement, ref syncCount, ref implementsEnumerable);
        }

        if (asyncCount == 1 && !implementsEnumerable)
        {
            isAsync = true;
            return asyncElement;
        }

        return syncCount == 1 && syncElement is { IsValueType: true } or { IsSealed: true, TypeKind: not TypeKind.TypeParameter }
            ? syncElement
            : null;
    }

    /// <summary>Records whether one type is a generic sequence interface, and its element type.</summary>
    /// <param name="candidate">The declared type or one of its interfaces.</param>
    /// <param name="asyncElement">The element type of the last <c>IAsyncEnumerable&lt;T&gt;</c> seen.</param>
    /// <param name="asyncCount">The number of <c>IAsyncEnumerable&lt;T&gt;</c> interfaces seen.</param>
    /// <param name="syncElement">The element type of the last <c>IEnumerable&lt;T&gt;</c> seen.</param>
    /// <param name="syncCount">The number of <c>IEnumerable&lt;T&gt;</c> interfaces seen.</param>
    /// <param name="implementsEnumerable">Set when the candidate is the non-generic <c>IEnumerable</c>.</param>
    internal static void ClassifySequenceInterface(
        ITypeSymbol candidate,
        ref ITypeSymbol? asyncElement,
        ref int asyncCount,
        ref ITypeSymbol? syncElement,
        ref int syncCount,
        ref bool implementsEnumerable)
    {
        if (candidate.SpecialType == SpecialType.System_Collections_IEnumerable)
        {
            implementsEnumerable = true;
            return;
        }

        if (candidate is not INamedTypeSymbol { IsGenericType: true, TypeArguments: [var element] } named)
        {
            return;
        }

        if (named.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
        {
            syncElement = element;
            syncCount++;
        }
        else if (named is { Name: "IAsyncEnumerable", TypeKind: TypeKind.Interface }
                 && RequestParameterParsingHelpers.IsInNamespace(named, "System.Collections.Generic"))
        {
            asyncElement = element;
            asyncCount++;
        }
    }

    /// <summary>Tries to parse an explicitly attributed body parameter.</summary>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <param name="bodyParameter">Receives the body parameter model.</param>
    /// <returns><see langword="true"/> when the parameter has a body attribute.</returns>
    internal static bool TryParseBodyParameter(
        IParameterSymbol parameter,
        string parameterType,
        in InterfaceGenerationContext context,
        out RequestParameterModel bodyParameter)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (!QueryParameterParsing.IsRefitAttribute(attribute.AttributeClass, QueryParameterParsing.BodyAttributeDisplayName))
            {
                continue;
            }

            var bodyInfo = RequestBodyParsing.ParseBodyAttribute(attribute);
            var formFields = bodyInfo.SerializationMethod == "UrlEncoded"
                ? RequestBodyParsing.TryBuildFormFields(
                    parameter.Type,
                    context)
                : null;
            var isAsyncJsonLines = false;
            var jsonLinesElement = bodyInfo.SerializationMethod == "JsonLines"
                ? FindJsonLinesElementType(
                    parameter.Type,
                    out isAsyncJsonLines)
                : null;
            bodyParameter = new(
                new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
                new RequestParameterPathModel(null, default, default, default, default),
                BuildParameterAttributes(parameter, context),
                RequestParameterKind.Body,
                new RequestParameterHeaderModel(string.Empty, default),
                string.Empty,
                new RequestParameterBodyModel(
                    bodyInfo.SerializationMethod,
                    bodyInfo.BufferMode,
                    formFields,
                    bodyInfo.Compression,
                    bodyInfo.CompressionLevel,
                    default,
                    jsonLinesElement is null ? null : AssemblyAliasQualification.QualifyType(jsonLinesElement, context),
                    isAsyncJsonLines),
                false);
            return true;
        }

        // The caller only reads the out value on the true branch, so skip building a discarded
        // Unsupported model (and its per-attribute BuildParameterAttributes allocations) here.
        bodyParameter = default;
        return false;
    }

    /// <summary>Tries to resolve a dynamic header name.</summary>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <param name="headerName">Receives the trimmed header name.</param>
    /// <returns><see langword="true"/> when the parameter has a supported header attribute.</returns>
    internal static bool TryGetHeaderName(
        IParameterSymbol parameter,
        [NotNullWhen(true)] out string? headerName)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (!QueryParameterParsing.IsRefitAttribute(attribute.AttributeClass, QueryParameterParsing.HeaderAttributeDisplayName))
            {
                continue;
            }

            var arguments = attribute.ConstructorArguments;
            if (arguments.IsEmpty || arguments[0].Value is not string candidateHeaderName
                                  || string.IsNullOrWhiteSpace(candidateHeaderName))
            {
                continue;
            }

            headerName = candidateHeaderName.Trim();
            return true;
        }

        headerName = null;
        return false;
    }

    /// <summary>Builds a dynamic header parameter.</summary>
    /// <param name="parameter">The parameter symbol.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="headerName">The resolved header name.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The header request model.</returns>
    internal static RequestParameterModel BuildHeaderParameter(
        IParameterSymbol parameter,
        string parameterType,
        string headerName,
        in InterfaceGenerationContext context) =>
        new(
            new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
            new RequestParameterPathModel(null, default, default, default, default),
            BuildParameterAttributes(parameter, context),
            RequestParameterKind.Header,
            new RequestParameterHeaderModel(headerName, default),
            string.Empty,
            new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
            false);

    /// <summary>Tries to parse a dynamic header collection parameter.</summary>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <param name="headerCollectionParameter">Receives the header collection parameter model.</param>
    /// <returns><see langword="true"/> when the parameter has a supported header collection attribute.</returns>
    internal static bool TryParseHeaderCollectionParameter(
        IParameterSymbol parameter,
        string parameterType,
        in InterfaceGenerationContext context,
        out RequestParameterModel headerCollectionParameter)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (!QueryParameterParsing.IsRefitAttribute(attribute.AttributeClass, QueryParameterParsing.HeaderCollectionAttributeDisplayName))
            {
                continue;
            }

            if (IsSupportedHeaderCollectionType(parameter.Type))
            {
                headerCollectionParameter = new(
                    new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
                    new RequestParameterPathModel(null, default, default, default, default),
                    BuildParameterAttributes(parameter, context),
                    RequestParameterKind.HeaderCollection,
                    new RequestParameterHeaderModel(string.Empty, default),
                    string.Empty,
                    new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
                    false);
                return true;
            }

            headerCollectionParameter = default;
            return false;
        }

        headerCollectionParameter = default;
        return false;
    }

    /// <summary>Tries to parse a <c>[Url]</c> parameter that supplies the absolute request URI.</summary>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <param name="urlParameter">Receives the url parameter model.</param>
    /// <returns><see langword="true"/> when the parameter carries <c>[Url]</c>.</returns>
    internal static bool TryParseUrlParameter(
        IParameterSymbol parameter,
        string parameterType,
        in InterfaceGenerationContext context,
        out RequestParameterModel urlParameter)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (!QueryParameterParsing.IsRefitAttribute(attribute.AttributeClass, QueryParameterParsing.UrlAttributeDisplayName))
            {
                continue;
            }

            var allowRelative = false;
            foreach (var argument in attribute.NamedArguments)
            {
                // AllowRelative is the attribute's only settable member.
                allowRelative |= Equals(argument.Value.Value, true);
            }

            urlParameter = new(
                new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
                new RequestParameterPathModel(null, default, default, default, default),
                BuildParameterAttributes(parameter, context),
                RequestParameterKind.Url,
                new RequestParameterHeaderModel(string.Empty, default),
                string.Empty,
                new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
                false) { AllowRelativeUrl = allowRelative };
            return true;
        }

        urlParameter = default;
        return false;
    }

    /// <summary>Determines whether a <c>[Url]</c> parameter type can be emitted inline.</summary>
    /// <param name="type">The parameter type.</param>
    /// <returns><see langword="true"/> for <see cref="string"/> or <see cref="Uri"/>; other types fall back to reflection.</returns>
    internal static bool IsInlineUrlType(ITypeSymbol type) =>
        type.SpecialType == SpecialType.System_String || IsUri(type);

    /// <summary>Tries to parse a request property parameter.</summary>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <param name="propertyParameter">Receives the property parameter model.</param>
    /// <returns><see langword="true"/> when the parameter has a property attribute.</returns>
    internal static bool TryParsePropertyParameter(
        IParameterSymbol parameter,
        string parameterType,
        in InterfaceGenerationContext context,
        out RequestParameterModel propertyParameter)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (!QueryParameterParsing.IsRefitAttribute(attribute.AttributeClass, QueryParameterParsing.PropertyAttributeDisplayName))
            {
                continue;
            }

            var arguments = attribute.ConstructorArguments;
            var propertyKey = !arguments.IsEmpty && arguments[0].Value is string { Length: > 0 } key
                ? key
                : parameter.MetadataName;
            propertyParameter = new(
                new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
                new RequestParameterPathModel(null, default, default, default, default),
                BuildParameterAttributes(parameter, context),
                RequestParameterKind.Property,
                new RequestParameterHeaderModel(string.Empty, default),
                propertyKey,
                new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
                false);
            return true;
        }

        propertyParameter = default;
        return false;
    }

    /// <summary>Builds the <c>Authorization</c> header parameter model for an <c>[Authorize]</c> parameter.</summary>
    /// <param name="parameter">The parameter symbol.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="scheme">The authorization scheme, prepended to the value as <c>"{scheme} "</c>.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The header parameter model that emits <c>Authorization: {scheme} {value}</c>.</returns>
    internal static RequestParameterModel BuildAuthorizeHeaderParameter(
        IParameterSymbol parameter,
        string parameterType,
        string scheme,
        in InterfaceGenerationContext context) =>
        new(
            new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
            new RequestParameterPathModel(null, default, default, default, default),
            BuildParameterAttributes(parameter, context),
            RequestParameterKind.Header,
            new RequestParameterHeaderModel("Authorization", $"{scheme} "),
            string.Empty,
            new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
            false);

    /// <summary>Builds an unsupported request parameter model.</summary>
    /// <param name="parameter">The parameter symbol.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The unsupported parameter model.</returns>
    internal static RequestParameterModel UnsupportedRequestParameter(
        IParameterSymbol parameter,
        string parameterType,
        in InterfaceGenerationContext context) =>
        new(
            new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
            new RequestParameterPathModel(null, default, default, default, default),
            BuildParameterAttributes(parameter, context),
            RequestParameterKind.Unsupported,
            new RequestParameterHeaderModel(string.Empty, default),
            string.Empty,
            new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
            false);

    /// <summary>Builds a path request parameter model.</summary>
    /// <param name="parameter">The parameter symbol.</param>
    /// <param name="parameterType">The parameter type.</param>
    /// <param name="locations">The parameter's location in the URL.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The path request model.</returns>
    internal static RequestParameterModel PathRequestParameter(
        IParameterSymbol parameter,
        string parameterType,
        Range[] locations,
        in InterfaceGenerationContext context) =>
        new(
            new RequestParameterIdentityModel(parameter.MetadataName, parameterType, CanBeNull(parameter.Type, parameter.NullableAnnotation)),
            new RequestParameterPathModel(locations, default, default, default, default),
            BuildParameterAttributes(parameter, context),
            RequestParameterKind.Path,
            new RequestParameterHeaderModel(string.Empty, default),
            string.Empty,
            new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
            false);

    /// <summary>
    /// Flattens a parameter's attributes into value-typed models so the incremental generator cache holds no
    /// Roslyn symbols. Attribute type names and argument expressions are precomputed for the emitter.
    /// </summary>
    /// <param name="parameter">The parameter to inspect.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The precomputed attribute models.</returns>
    internal static ParameterAttributeModel[] BuildParameterAttributes(
        IParameterSymbol parameter,
        in InterfaceGenerationContext context)
    {
        var attributes = parameter.GetAttributes();
        if (attributes.IsEmpty)
        {
            return [];
        }

        // Every bound attribute yields a model and every argument yields an entry, so the counts are known up front.
        // Fill exact-sized arrays and wrap them without a copy instead of growing lists and copying each into fresh
        // backing storage, which allocated a list object plus a duplicate array per collection.
        var models = new ParameterAttributeModel[attributes.Length];
        var count = 0;
        foreach (var attribute in attributes)
        {
            // Roslyn leaves the class unset only for an attribute that does not bind, which already fails the build.
            switch (attribute.AttributeClass)
            {
                case { } attributeClass:
                    {
                        models[count] = new(
                            AssemblyAliasQualification.QualifyType(attributeClass, context),
                            BuildConstructorArgumentExpressions(attribute.ConstructorArguments, context),
                            BuildNamedArgumentExpressions(attribute.NamedArguments, context));
                        count++;
                        break;
                    }
            }
        }

        return count == models.Length ? models : [.. models.AsSpan(0, count)];
    }

    /// <summary>Renders an attribute's positional arguments into an equatable array of source expressions.</summary>
    /// <param name="constructorArguments">The attribute's constructor arguments.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The rendered expressions, empty when the attribute has no positional arguments.</returns>
    internal static string[] BuildConstructorArgumentExpressions(
        ImmutableArray<TypedConstant> constructorArguments,
        in InterfaceGenerationContext context)
    {
        if (constructorArguments.IsEmpty)
        {
            return [];
        }

        var expressions = new string[constructorArguments.Length];
        for (var i = 0; i < constructorArguments.Length; i++)
        {
            expressions[i] = ConstantValueToString(constructorArguments[i], context);
        }

        return expressions;
    }

    /// <summary>Renders an attribute's named arguments into an equatable array of key/expression pairs.</summary>
    /// <param name="namedArguments">The attribute's named arguments.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The rendered pairs, empty when the attribute has no named arguments.</returns>
    internal static NamedAttributeArgument[] BuildNamedArgumentExpressions(
        ImmutableArray<KeyValuePair<string, TypedConstant>> namedArguments,
        in InterfaceGenerationContext context)
    {
        if (namedArguments.IsEmpty)
        {
            return [];
        }

        var pairs = new NamedAttributeArgument[namedArguments.Length];
        for (var i = 0; i < namedArguments.Length; i++)
        {
            pairs[i] = new(namedArguments[i].Key, ConstantValueToString(namedArguments[i].Value, context));
        }

        return pairs;
    }

    /// <summary>Renders a typed constant attribute argument as the C# source expression the emitter writes.</summary>
    /// <param name="argument">The typed constant.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The source expression, or <c>"null"</c> when the value is null.</returns>
    internal static string ConstantValueToString(
        TypedConstant argument,
        in InterfaceGenerationContext context)
    {
        // A null argument of any kind, a null array included, has no value and falls through to the last arm.
        var result = argument switch
        {
            { IsNull: false, Kind: TypedConstantKind.Enum, Type: { } enumType } => $"({AssemblyAliasQualification.QualifyType(enumType, context)}){argument.Value}",
            { Kind: TypedConstantKind.Type, Value: ITypeSymbol typeValue } => $"typeof({AssemblyAliasQualification.QualifyType(typeValue, context)})",
            { IsNull: false, Kind: TypedConstantKind.Array } => RenderConstantArray(argument, context),

            // Reading Value on an array constant throws, so a null array must not reach the primitive arm.
            { Kind: TypedConstantKind.Array } => string.Empty,
            { Value: { } primitive } => SymbolDisplay.FormatPrimitive(primitive, true, false),
            _ => string.Empty
        };

        return result is { Length: > 0 } ? result : "null";
    }

    /// <summary>Renders an array-valued attribute argument as a C# array-creation expression.</summary>
    /// <param name="argument">The array typed constant.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The <c>new[] { ... }</c> source expression.</returns>
    internal static string RenderConstantArray(
        TypedConstant argument,
        in InterfaceGenerationContext context)
    {
        List<string> parts = [with(argument.Values.Length)];
        foreach (var value in argument.Values)
        {
            parts.Add(ConstantValueToString(value, context));
        }

        return $"new[] {{ {string.Join(", ", parts)} }}";
    }

    /// <summary>Determines whether generated code needs a null-safe dereference for a parameter value.</summary>
    /// <param name="type">The parameter type.</param>
    /// <param name="nullableAnnotation">The parameter nullable annotation.</param>
    /// <returns><see langword="true"/> when generated code should guard the value before dereferencing it.</returns>
    internal static bool CanBeNull(ITypeSymbol type, NullableAnnotation nullableAnnotation) =>
        type switch
        {
            INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } => true,
            ITypeParameterSymbol typeParameter => !typeParameter.HasValueTypeConstraint,
            _ => !type.IsValueType || nullableAnnotation == NullableAnnotation.Annotated
        };

    /// <summary>Determines whether a header collection parameter matches existing runtime semantics.</summary>
    /// <param name="type">The parameter type.</param>
    /// <returns><see langword="true"/> when the type is supported.</returns>
    internal static bool IsSupportedHeaderCollectionType(ITypeSymbol type) =>
        type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
        == "global::System.Collections.Generic.IDictionary<string, string>";
}
