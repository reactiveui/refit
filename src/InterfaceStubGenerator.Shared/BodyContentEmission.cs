// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Generator;

/// <summary>Emits the inline request content assignment, including the form-body unroll fast path.</summary>
internal static class BodyContentEmission
{
    /// <summary>Builds request content assignment for an inline generated method.</summary>
    /// <param name="plan">The method-scope locals and pre-built request fragments.</param>
    /// <param name="bodyParameter">The method's body parameter.</param>
    /// <param name="supportsNullable">Whether the consumer compilation supports nullable reference type syntax.</param>
    /// <param name="emission">The shared emission locals and helper state.</param>
    /// <param name="methodAdditionalIndent">The additional indentation for the method body.</param>
    /// <returns>The generated content assignment.</returns>
    internal static string BuildInlineContent(
        in InlineRequestEmission.InlineMethodPlan plan,
        in RequestParameterModel bodyParameter,
        bool supportsNullable,
        in QueryParameterEmission.InlineValueEmission emission,
        int methodAdditionalIndent)
    {
        var bodyIndent = SpanBufferEmission.Indent(Emitter.MethodBodyIndentation + methodAdditionalIndent);
        var requestLocal = plan.RequestLocal;
        var settingsLocal = plan.SettingsLocal;
        var compression = BuildContentCompression(bodyParameter, requestLocal, settingsLocal, bodyIndent);
        if (bodyParameter.Body.BodySerializationMethod == "UrlEncoded")
        {
            // A body whose whole shape the generator resolved is flattened straight-line; any other body (an object,
            // an interface, a recursive type) is flattened by the run-time form map.
            return (bodyParameter.Body.FormFields is { } formFields
                ? FormBodyEmission.BuildInlineFormUnroll(
                    bodyParameter,
                    formFields,
                    requestLocal,
                    supportsNullable,
                    emission,
                    plan.Locals)
                : $$"""
                    {{bodyIndent}}{{requestLocal}}.Content = global::Refit.GeneratedRequestRunner.CreateUrlEncodedBodyContent<{{bodyParameter.Identity.Type}}>(
                    {{bodyIndent}}    {{settingsLocal}},
                    {{bodyIndent}}    @{{bodyParameter.Identity.Name}});

                    """) + compression;
        }

        return BuildInlineJsonBody(plan, bodyParameter, bodyIndent) + compression;
    }

    /// <summary>Builds the content assignment for a JSON body: JSON Lines, or a body serialized through the content
    /// serializer with explicit <c>JsonTypeInfo&lt;T&gt;</c> metadata when the method declares a parameter for it.</summary>
    /// <param name="plan">The method-scope locals and pre-built request fragments.</param>
    /// <param name="bodyParameter">The body parameter model.</param>
    /// <param name="bodyIndent">The method body indentation.</param>
    /// <returns>The generated content assignment.</returns>
    internal static string BuildInlineJsonBody(
        in InlineRequestEmission.InlineMethodPlan plan,
        in RequestParameterModel bodyParameter,
        string bodyIndent)
    {
        var settingsLocal = plan.SettingsLocal;
        if (bodyParameter.Body.BodySerializationMethod == "JsonLines" && bodyParameter.Body.JsonLinesElementType is { } elementType)
        {
            var factory = bodyParameter.Body.IsAsyncJsonLines
                ? "CreateAsyncJsonLinesBodyContent"
                : "CreateTypedJsonLinesBodyContent";

            return $$"""
                {{bodyIndent}}{{plan.RequestLocal}}.Content = global::Refit.GeneratedRequestRunner.{{factory}}<{{elementType}}>(
                {{bodyIndent}}    {{settingsLocal}},
                {{bodyIndent}}    @{{bodyParameter.Identity.Name}});

                """;
        }

        if (bodyParameter.Body.BodySerializationMethod == "JsonLines")
        {
            return $$"""
                {{bodyIndent}}{{plan.RequestLocal}}.Content = global::Refit.GeneratedRequestRunner.CreateJsonLinesBodyContent<{{bodyParameter.Identity.Type}}>(
                {{bodyIndent}}    {{settingsLocal}},
                {{bodyIndent}}    @{{bodyParameter.Identity.Name}});

                """;
        }

        var typeInfoArgument = plan.BodyTypeInfoExpression is { } typeInfoExpression
            ? $"{bodyIndent}    {typeInfoExpression},\n"
            : string.Empty;

        return $$"""
            {{bodyIndent}}{{plan.RequestLocal}}.Content = global::Refit.GeneratedRequestRunner.CreateBodyContent<{{bodyParameter.Identity.Type}}>(
            {{bodyIndent}}    {{settingsLocal}},
            {{bodyIndent}}    @{{bodyParameter.Identity.Name}},
            {{typeInfoArgument}}{{bodyIndent}}    {{InlineRequestEmission.BuildBodySerializationMethodExpression(bodyParameter)}},
            {{bodyIndent}}    {{LiteralEmissionHelpers.BuildStreamBodyExpression(bodyParameter, settingsLocal)}});

            """;
    }

    /// <summary>Emits the content-coding wrap for a body, or nothing when no coding can apply.</summary>
    /// <param name="bodyParameter">The body parameter model.</param>
    /// <param name="requestLocal">The generated request message local name.</param>
    /// <param name="settingsLocal">The generated settings local name.</param>
    /// <param name="bodyIndent">The method body indentation.</param>
    /// <returns>The wrap statement, or an empty string.</returns>
    /// <remarks>
    /// A body that declares <c>None</c> can never be compressed, so nothing is emitted for it. Every other body emits
    /// the wrap, because <c>Default</c> resolves against <c>RefitSettings</c> at request time.
    /// </remarks>
    internal static string BuildContentCompression(
        in RequestParameterModel bodyParameter,
        string requestLocal,
        string settingsLocal,
        string bodyIndent)
    {
        var compression = bodyParameter.Body.Compression ?? "Default";

        return compression == "None"
            ? string.Empty
            : $$"""
                {{bodyIndent}}{{requestLocal}}.Content = global::Refit.GeneratedRequestRunner.CompressBodyContent(
                {{bodyIndent}}    {{requestLocal}}.Content,
                {{bodyIndent}}    {{settingsLocal}},
                {{bodyIndent}}    global::Refit.RequestCompression.{{compression}},
                {{bodyIndent}}    global::System.IO.Compression.CompressionLevel.{{bodyParameter.Body.CompressionLevel ?? "Optimal"}});

                """;
    }

    /// <summary>Builds the key expression for one unrolled form field, picking the serializer-aware helper when the field has serializer names.</summary>
    /// <param name="field">The form field descriptor.</param>
    /// <param name="settingsLocal">The settings local name.</param>
    /// <param name="propertyNameLiteral">The CLR property name literal.</param>
    /// <param name="explicitNameLiteral">The explicit name literal, or <c>null</c>.</param>
    /// <param name="prefixSegmentLiteral">The prefix segment literal, or <c>null</c>.</param>
    /// <returns>The key expression source.</returns>
    internal static string BuildFormKeyExpression(
        FormFieldModel field,
        string settingsLocal,
        string propertyNameLiteral,
        string explicitNameLiteral,
        string prefixSegmentLiteral)
    {
        if (field.JsonName is null && field.NewtonsoftName is null && field.XmlName is null)
        {
            return $"global::Refit.GeneratedRequestRunner.BuildQueryKey({settingsLocal}, {propertyNameLiteral}, {explicitNameLiteral}, {prefixSegmentLiteral})";
        }

        var json = LiteralEmissionHelpers.ToNullableCSharpStringLiteral(field.JsonName);
        var newtonsoft = LiteralEmissionHelpers.ToNullableCSharpStringLiteral(field.NewtonsoftName);
        var xml = LiteralEmissionHelpers.ToNullableCSharpStringLiteral(field.XmlName);
        return $"global::Refit.GeneratedRequestRunner.BuildFormKey({settingsLocal}, {propertyNameLiteral}, {explicitNameLiteral}, {json}, {newtonsoft}, {xml}, {prefixSegmentLiteral})";
    }
}
