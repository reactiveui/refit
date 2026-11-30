// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.CodeAnalysis;

namespace Refit.Generator;

/// <summary>Parses candidate interfaces and methods into the models used to generate Refit stubs.</summary>
/// <content>Dotted <c>{param.Prop}</c> object path placeholder binding.</content>
internal static class PathObjectParameterParsing
{
    /// <summary>Classifies a dotted <c>{param.Prop}</c> object parameter into its path bindings and residual query.</summary>
    /// <param name="parameter">The enclosing object parameter.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="context">The lookup state carrying the placeholder locations and generation context.</param>
    /// <returns>
    /// The parsed path-object parameter carrying its property-to-path bindings and, for any property not bound to the
    /// path, a flattened residual query. Falls back when a placeholder property is unresolvable or non-simple, or when
    /// a residual property has a shape the query flattener cannot render inline.
    /// </returns>
    internal static RequestParsing.ParsedRequestParameter BuildPathObjectBinding(
        IParameterSymbol parameter,
        string parameterType,
        in RequestParsing.LooseParameterContext context)
    {
        if (TryBuildPathObjectBindings(parameter, context.UrlName, context) is not { } bindings)
        {
            return RequestParameterParsing.UnsupportedParameter(parameter, parameterType, context.Generation, InlineFallbackReason.UnresolvedPathProperty);
        }

        HashSet<string> boundPropertyNames = [with(StringComparer.Ordinal)];
        foreach (var binding in bindings)
        {
            _ = boundPropertyNames.Add(binding.TopLevelClrName);
        }

        // The reflection builder splits a bound object between the path and the query: matched properties fill the
        // placeholders, and every other public readable property is flattened into the query string. Mirror that by
        // flattening the declared type's residual properties; an unsupported residual shape falls the whole parameter
        // back so the query is never emitted partially.
        if (!TryBuildPathResidualQuery(parameter, context.UrlName, boundPropertyNames, context.FormattableSymbol, context.Generation, out var residualQuery))
        {
            return RequestParameterParsing.UnsupportedParameter(parameter, parameterType, context.Generation, InlineFallbackReason.UnsupportedPathObjectQuery);
        }

        var model = BuildPathObjectParameter(parameter, parameterType, bindings, context.Generation);
        return new(residualQuery is null ? model : model with { Query = residualQuery }, true, 0, 0, 0);
    }

    /// <summary>Flattens the properties of a path-bound object that are not consumed by a path placeholder into a query.</summary>
    /// <param name="parameter">The enclosing object parameter.</param>
    /// <param name="urlName">The parameter's resolved URL name.</param>
    /// <param name="boundPropertyNames">The property names already bound to path placeholders, excluded from the query.</param>
    /// <param name="formattableSymbol">The resolved <c>System.IFormattable</c> symbol, or null when unavailable.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <param name="residualQuery">Receives the residual object query, or null when every property is bound to the path.</param>
    /// <returns><see langword="false"/> when a residual property cannot flatten inline and the parameter must fall back.</returns>
    internal static bool TryBuildPathResidualQuery(
        IParameterSymbol parameter,
        string urlName,
        HashSet<string> boundPropertyNames,
        INamedTypeSymbol? formattableSymbol,
        in InterfaceGenerationContext context,
        out QueryParameterModel? residualQuery)
    {
        residualQuery = null;

        var data = QueryParameterParsing.ParseParameterQueryData(parameter);
        var parameterPrefixSegment = string.IsNullOrWhiteSpace(data.Prefix) ? null : data.Prefix + data.Delimiter;

        // A constrained generic parameter flattens its residual properties against the constraint's class type - the
        // same declared shape the reflection builder walks once the generic method is closed over its argument. An
        // unconstrained or interface-only parameter has no class type to flatten, so it keeps using reflection.
        var flattenType = ResolveConstraintClassType(parameter.Type);

        // A path-bound property is always a simple scalar, so it flattens here without issue; a null result therefore
        // means a residual property has an unsupported shape, which falls the whole parameter back to reflection.
        var properties = QueryObjectPropertyParsing.TryBuildQueryObjectProperties(flattenType, parameterPrefixSegment, formattableSymbol, context);
        if (properties is null)
        {
            return false;
        }

        List<QueryObjectPropertyModel> residual = [];
        foreach (var property in properties)
        {
            if (!boundPropertyNames.Contains(property.Names.ClrName))
            {
                residual.Add(property);
            }
        }

        if (residual.Count == 0)
        {
            return true;
        }

        residualQuery = new(
            urlName,
            QueryParameterShape.Object,
            new QueryValueRenderingModel(
                false,
                QueryParameterParsing.HasParameterAttribute(parameter, QueryParameterParsing.EncodedAttributeDisplayName),
                data.CollectionFormatValue,
                false,
                QueryParameterParsing.BuildValueFormat(flattenType, null, formattableSymbol, context)),
            [.. residual],
            null,
            null,
            data.Delimiter ?? QueryParameterParsing.DefaultNestingDelimiter);
        return true;
    }

    /// <summary>Resolves the dotted <c>{param.Prop}</c> placeholders bound to a parameter into path property bindings.</summary>
    /// <param name="parameter">The enclosing object parameter.</param>
    /// <param name="urlName">The parameter's resolved URL name.</param>
    /// <param name="context">The lookup state carrying the placeholder locations and generation context.</param>
    /// <returns>The property bindings, or null when any placeholder cannot be resolved to a simple readable property.</returns>
    internal static PathObjectBindingModel[]? TryBuildPathObjectBindings(
        IParameterSymbol parameter,
        string urlName,
        in RequestParsing.LooseParameterContext context)
    {
        var prefix = $"{urlName}.";
        List<PathObjectBindingModel> bindings = [];
        var occurrences = context.ParameterLocations.Occurrences;
        for (var index = 0; index < occurrences.Length; index++)
        {
            var key = occurrences[index].Name;
            if (key.Length <= prefix.Length || !key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Resolve each distinct dotted placeholder once, in first-occurrence order, then bind every range it
            // covers - a repeated placeholder must not re-walk the property chain.
            if (HasEarlierNameMatch(occurrences, key, index))
            {
                continue;
            }

            // A single-level {param.Prop} binds a direct property; a dotted {param.a.b} binds a nested chain, walked
            // with null-conditional access so a null link renders empty exactly as the reflection builder does.
            var propertyPath = key[prefix.Length..];
            if (TryResolvePathPropertyChain(parameter.Type, propertyPath, context) is not { } chain)
            {
                return null;
            }

            foreach (var occurrence in occurrences)
            {
                if (string.Equals(occurrence.Name, key, StringComparison.OrdinalIgnoreCase))
                {
                    bindings.Add(new(occurrence.Location, chain.AccessPath, chain.TopLevelName, chain.PropertyType, chain.ValueFormat, chain.CanBeNull));
                }
            }
        }

        if (bindings.Count == 0)
        {
            return null;
        }

        // The path builder appends fragments in template order, so bindings must be sorted by placeholder position.
        bindings.Sort(static (left, right) => left.Location.Start.Value.CompareTo(right.Location.Start.Value));
        return [.. bindings];
    }

    /// <summary>Resolves a dotted path placeholder (single or nested) into its access expression and formatting metadata.</summary>
    /// <param name="rootType">The enclosing object parameter's type.</param>
    /// <param name="propertyPath">The placeholder text after the parameter name (e.g. <c>Slug</c> or <c>a.b</c>).</param>
    /// <param name="context">The lookup state carrying the generation context.</param>
    /// <returns>The resolved access path, top-level property, final type, formatting strategy and nullability, or null.</returns>
    internal static (string AccessPath, string TopLevelName, string PropertyType, InlineValueFormatModel ValueFormat, bool CanBeNull)?
        TryResolvePathPropertyChain(
            ITypeSymbol rootType,
            string propertyPath,
            in RequestParsing.LooseParameterContext context)
    {
        var segments = propertyPath.Split('.');
        if (FindReadablePathProperty(rootType, segments[0]) is not { } firstProperty)
        {
            return null;
        }

        List<string> names = [with(segments.Length), firstProperty.Name];
        var finalProperty = firstProperty;
        var currentType = finalProperty.Type;
        for (var i = 1; i < segments.Length; i++)
        {
            if (FindReadablePathProperty(currentType, segments[i]) is not { } property)
            {
                return null;
            }

            names.Add(property.Name);
            finalProperty = property;
            currentType = property.Type;
        }

        if (!RequestParameterKindParsing.IsSimpleType(finalProperty.Type, context.FormattableSymbol))
        {
            return null;
        }

        var propertyType = AssemblyAliasQualification.QualifyType(finalProperty.Type, context.Generation);
        var canBeNull = RequestParameterKindParsing.CanBeNull(finalProperty.Type, finalProperty.NullableAnnotation);

        // A single-level binding keeps the span-formattable fast path.
        if (segments.Length == 1)
        {
            return (names[0], names[0], propertyType, QueryParameterParsing.BuildValueFormat(finalProperty.Type, null, context.FormattableSymbol, context.Generation), canBeNull);
        }

        // A nested chain yields null for a missing intermediate through '?.', so a value-type final link is nullable here.
        // An enum renders through its generated map, closing the chain before the unwrap; every other nested value is
        // formatted through the URL parameter formatter (FormatterOnly), matching the reflection builder's walk.
        if (finalProperty.Type.TypeKind == TypeKind.Enum)
        {
            var enumFormat = QueryParameterParsing.BuildValueFormat(finalProperty.Type, null, context.FormattableSymbol, context.Generation);
            return (string.Join("?.", names), names[0], propertyType, enumFormat with { IsNullableValueType = true }, true);
        }

        var formatterOnly = new InlineValueFormatModel(InlineFormatKind.FormatterOnly, null, propertyType, IsNullableValueType: false, EnumMembers: null);
        return (string.Join("?.", names), names[0], propertyType, formatterOnly, canBeNull);
    }

    /// <summary>Finds a public readable property on a type or its base types by case-insensitive name.</summary>
    /// <param name="type">The declared parameter type.</param>
    /// <param name="propertyName">The property name from the dotted placeholder.</param>
    /// <returns>The matching property, or null when none is readable.</returns>
    internal static IPropertySymbol? FindReadablePathProperty(
        ITypeSymbol type,
        string propertyName)
    {
        // A generic type parameter has no members of its own; the reflection builder binds against the closed generic
        // method's concrete argument. A class or interface constraint exposes those members at compile time, so resolve
        // the placeholder against each constraint type exactly as a declared type is resolved.
        if (type is ITypeParameterSymbol typeParameter)
        {
            foreach (var constraintType in typeParameter.ConstraintTypes)
            {
                if (FindReadablePathProperty(constraintType, propertyName) is { } constraintProperty)
                {
                    return constraintProperty;
                }
            }

            return null;
        }

        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is IPropertySymbol property
                    && string.Equals(
                        property.Name,
                        propertyName,
                        StringComparison.OrdinalIgnoreCase)
                    && RequestBodyParsing.IsReadableFormProperty(property))
                {
                    return property;
                }
            }
        }

        return null;
    }

    /// <summary>Resolves a generic type parameter to the class constraint used to flatten its residual query properties.</summary>
    /// <param name="type">The declared parameter type.</param>
    /// <returns>The constraint's class type when <paramref name="type"/> is a type parameter so constrained; otherwise the type unchanged.</returns>
    /// <remarks>
    /// Only a class constraint exposes a statically-known, flattenable property set. A type parameter can carry at most
    /// one class constraint, so the resolution is unambiguous; an interface-only or unconstrained parameter resolves to
    /// itself, which the query flattener rejects, keeping it on the reflection request builder.
    /// </remarks>
    internal static ITypeSymbol ResolveConstraintClassType(
        ITypeSymbol type)
    {
        if (type is not ITypeParameterSymbol typeParameter)
        {
            return type;
        }

        foreach (var constraintType in typeParameter.ConstraintTypes)
        {
            // A constraint may itself be a type parameter (where T : U), so resolve through it to the underlying class.
            var resolved = ResolveConstraintClassType(constraintType);
            if (resolved.TypeKind == TypeKind.Class && resolved.SpecialType != SpecialType.System_Object)
            {
                return resolved;
            }
        }

        return type;
    }

    /// <summary>Builds the path parameter model for an object whose dotted placeholders bind its properties.</summary>
    /// <param name="parameter">The enclosing object parameter.</param>
    /// <param name="parameterType">The parameter type display string.</param>
    /// <param name="bindings">The resolved property bindings.</param>
    /// <param name="context">The interface generation context, used to qualify extern-aliased types.</param>
    /// <returns>The path parameter model carrying the property bindings.</returns>
    internal static RequestParameterModel BuildPathObjectParameter(
        IParameterSymbol parameter,
        string parameterType,
        PathObjectBindingModel[] bindings,
        in InterfaceGenerationContext context) =>
        new(
            new RequestParameterIdentityModel(parameter.MetadataName, parameterType, RequestParameterKindParsing.CanBeNull(parameter.Type, parameter.NullableAnnotation)),
            new RequestParameterPathModel(null, default, default, default, bindings),
            RequestParameterKindParsing.BuildParameterAttributes(parameter, context),
            RequestParameterKind.Path,
            new RequestParameterHeaderModel(string.Empty, default),
            string.Empty,
            new RequestParameterBodyModel(string.Empty, BodyBufferMode.None, default, default, default, default, default, default),
            false);

    /// <summary>Determines whether a placeholder name already appeared before a given index (case-insensitively).</summary>
    /// <param name="occurrences">The placeholder occurrences in template order.</param>
    /// <param name="name">The placeholder name to search for.</param>
    /// <param name="before">The exclusive upper bound index.</param>
    /// <returns><see langword="true"/> when an earlier occurrence carries the same name.</returns>
    internal static bool HasEarlierNameMatch(
        ReadOnlySpan<RequestParsing.PathPlaceholderOccurrence> occurrences,
        string name,
        int before)
    {
        for (var index = 0; index < before; index++)
        {
            if (string.Equals(occurrences[index].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
