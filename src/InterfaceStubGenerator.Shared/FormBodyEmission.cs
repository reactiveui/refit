// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Generator;

/// <summary>
/// Emits straight-line form-url-encoded body serialization: scalars, collections, dictionaries and nested objects are
/// all flattened at compile time from their declared types, matching the keys and values the run-time form map produces.
/// </summary>
internal static class FormBodyEmission
{
    /// <summary>The default delimiter composing a nested key from its parent key.</summary>
    internal const string DefaultNestingDelimiter = ".";

    /// <summary>The largest initial capacity given to the generated entry list.</summary>
    internal const int MaxInitialEntryCapacity = 64;

    /// <summary>The value of <c>CollectionFormat.Multi</c>, which repeats the key once per element.</summary>
    internal const int MultiCollectionFormatValue = 5;

    /// <summary>The base name of the generated locals that hold a form key.</summary>
    private const string KeyLocalName = "______formKey";

    /// <summary>Emits straight-line form-url-encoded body serialization for a body whose shape the generator can see.</summary>
    /// <param name="bodyParameter">The URL-encoded body parameter model.</param>
    /// <param name="fields">The body's resolved form fields.</param>
    /// <param name="requestLocal">The generated request message local name.</param>
    /// <param name="supportsNullable">Whether the consumer compilation supports nullable reference type syntax.</param>
    /// <param name="emission">The shared emission locals and helper state.</param>
    /// <param name="locals">The method-scope unique local name builder.</param>
    /// <returns>The generated content assignment.</returns>
    internal static string BuildInlineFormUnroll(
        in RequestParameterModel bodyParameter,
        FormFieldModel[] fields,
        string requestLocal,
        bool supportsNullable,
        in QueryParameterEmission.InlineValueEmission emission,
        UniqueNameBuilder locals)
    {
        var settingsLocal = emission.SettingsLocal;
        var bodyIndent = SpanBufferEmission.Indent(Emitter.MethodBodyIndentation);
        var inner = $"{bodyIndent}    ";
        var bodyExpr = $"@{bodyParameter.Identity.Name}";
        var entriesLocal = locals.New("______formEntries");

        // Nullable reference annotations are a C# 8 feature; older consumers get the unannotated types, which also match
        // the .NET Framework/netstandard FormUrlEncodedContent constructor signature. The generated code stays
        // compilable down to the C# 7.3 floor (explicit KeyValuePair construction, != null guards - no C# 9 syntax).
        var nullable = supportsNullable ? "?" : string.Empty;
        var kvpType = $"global::System.Collections.Generic.KeyValuePair<string{nullable}, string{nullable}>";
        var exactLocal = FieldsHavePolymorphicObject(fields) ? locals.New("______formExact") : null;
        var keyFolding = new FormKeyFolding(locals.New("______formDefaultKeys"));
        var context = new FormEmissionContext(new(bodyExpr, entriesLocal, inner, $"new {kvpType}", locals), emission, exactLocal, keyFolding);

        var adds = new PooledStringBuilder();
        AppendFormFields(adds, fields, in context, new(bodyExpr, null, DefaultNestingDelimiter, inner, string.Empty, true));

        var runtimeContent =
            $"global::Refit.GeneratedRequestRunner.CreateUrlEncodedBodyContent<{bodyParameter.Identity.Type}>({settingsLocal}, {bodyExpr})";
        var generatedContent = $"new global::System.Net.Http.FormUrlEncodedContent({entriesLocal})";

        // A nested value whose run-time type is not its declared type is flattened by the run-time form map, so the
        // derived members are sent; one mismatch sends the whole body that way, as it would be without a generated path.
        var assignment = exactLocal is null
            ? $"{requestLocal}.Content = {generatedContent};"
            : $"{requestLocal}.Content = {exactLocal} ? (global::System.Net.Http.HttpContent){generatedContent} : {runtimeContent};";
        var exactDeclaration = exactLocal is null ? string.Empty : $"{inner}var {exactLocal} = true;\n";

        // A nested key is a compile-time constant while the key formatter is the default, which saves composing it per request.
        var keyFoldingDeclaration = keyFolding.IsUsed
            ? $"{inner}var {keyFolding.Local} = global::Refit.GeneratedRequestRunner.UsesDefaultUrlParameterKeyFormatting({settingsLocal});\n"
            : string.Empty;

        // CanUnrollForm rejects the null, HttpContent, Stream, string, and dictionary bodies the run-time form map
        // special-cases; a serializer that does not report its name style resolves field names differently, so it falls back too.
        return $$"""
            {{bodyIndent}}if ({{settingsLocal}}.ContentSerializer is global::Refit.IContentSerializerNameStyle
            {{inner}}    && global::Refit.GeneratedRequestRunner.CanUnrollForm({{bodyExpr}}))
            {{bodyIndent}}{
            {{inner}}var {{entriesLocal}} = new global::System.Collections.Generic.List<{{kvpType}}>({{EstimateEntryCount(fields)}});
            {{exactDeclaration}}{{keyFoldingDeclaration}}{{adds}}{{inner}}{{assignment}}
            {{bodyIndent}}}
            {{bodyIndent}}else
            {{bodyIndent}}{
            {{inner}}{{requestLocal}}.Content = {{runtimeContent}};
            {{bodyIndent}}}

            """;
    }

    /// <summary>Counts the entries the fields add when every value is present, capped, to size the entry list once.</summary>
    /// <param name="fields">The field descriptors.</param>
    /// <returns>One per scalar, collection and dictionary field at any depth, up to <see cref="MaxInitialEntryCapacity"/>.</returns>
    internal static int EstimateEntryCount(FormFieldModel[] fields)
    {
        var count = 0;
        foreach (var field in fields)
        {
            count += field.Node is { Kind: FormValueKind.Object, Fields: { } objectFields } ? EstimateEntryCount(objectFields) : 1;
            if (count >= MaxInitialEntryCapacity)
            {
                return MaxInitialEntryCapacity;
            }
        }

        return count;
    }

    /// <summary>Determines whether any field, at any depth, is a nested object whose run-time type can differ from its declared type.</summary>
    /// <param name="fields">The field descriptors.</param>
    /// <returns><see langword="true"/> when a run-time type check is emitted.</returns>
    internal static bool FieldsHavePolymorphicObject(FormFieldModel[] fields)
    {
        foreach (var field in fields)
        {
            if (field.Node is { } node && NodeHasPolymorphicObject(node))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether a value of any shape contains a nested object whose run-time type can differ from its declared type.</summary>
    /// <param name="node">The value's shape.</param>
    /// <returns><see langword="true"/> when the value or something inside it needs a run-time type check.</returns>
    internal static bool NodeHasPolymorphicObject(FormValueNode node) =>
        node switch
        {
            { Kind: FormValueKind.Dictionary, ValueNode: { } valueNode } => NodeHasPolymorphicObject(valueNode),
            { Kind: FormValueKind.Object, Fields: { } objectFields } => node.PolymorphicTypeName is not null || FieldsHavePolymorphicObject(objectFields),
            _ => false
        };

    /// <summary>Appends the statements adding every field of one object to the form entry list.</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="fields">The object's field descriptors.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="scope">Where the fields are read from and how their keys compose.</param>
    internal static void AppendFormFields(
        PooledStringBuilder sb,
        FormFieldModel[] fields,
        in FormEmissionContext context,
        in FormFieldScope scope)
    {
        foreach (var field in fields)
        {
            AppendFormField(sb, field, in context, in scope);
        }
    }

    /// <summary>Appends the statements adding one field to the unrolled form entry list.</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="field">The form field descriptor.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="scope">Where the field is read from and how its key composes.</param>
    internal static void AppendFormField(
        PooledStringBuilder sb,
        FormFieldModel field,
        in FormEmissionContext context,
        in FormFieldScope scope)
    {
        var indent = scope.Indentation;
        var valueLocal = context.Site.Locals.New("______formValue");
        var key = BuildFormFieldKey(field, in scope, in context);

        _ = sb.Append(indent).Append("var ").Append(valueLocal).Append(" = ").Append(scope.AccessExpr).Append(".@").Append(field.PropertyName).AppendLine(";");

        // A non-nullable value type is always present, so it is added unconditionally.
        if (!field.CanBeNull)
        {
            AppendFormFieldValue(sb, field, valueLocal, in key, in context, in scope, indent);
            return;
        }

        // "!= null" (not the C# 9 "is not null" pattern) keeps the emitted null guard compilable down to C# 7.3.
        var childIndent = $"{indent}    ";
        _ = sb.Append(indent).Append("if (").Append(valueLocal).AppendLine(" != null)")
            .Append(indent).AppendLine("{");
        AppendFormFieldValue(sb, field, valueLocal, in key, in context, in scope, childIndent);
        _ = sb.Append(indent).AppendLine("}");

        // A null value is omitted unless the field opts in via [Query(SerializeNull = true)], which emits an empty value.
        if (!field.SerializeNull)
        {
            return;
        }

        _ = sb.Append(indent).AppendLine("else")
            .Append(indent).AppendLine("{");
        AppendFormEntryAdd(sb, in context, childIndent, key.Expression, "string.Empty");
        _ = sb.Append(indent).AppendLine("}");
    }

    /// <summary>Appends the entries a non-null field value contributes.</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="field">The form field descriptor.</param>
    /// <param name="valueLocal">The local holding the field value.</param>
    /// <param name="key">The field key.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="scope">Where the field is read from and how its key composes.</param>
    /// <param name="indent">The statement indentation.</param>
    internal static void AppendFormFieldValue(
        PooledStringBuilder sb,
        FormFieldModel field,
        string valueLocal,
        in FormKey key,
        in FormEmissionContext context,
        in FormFieldScope scope,
        string indent)
    {
        // The parser gives a field either a nested shape or, for a simple value, the format that renders it.
        if (field.Node is not { } node)
        {
            if (field.ValueFormat is { } valueFormat)
            {
                AppendFormEntryAdd(sb, in context, indent, key.Expression, BuildFormValueExpression(valueFormat, valueLocal, field.Format, in context));
            }

            return;
        }

        var collectionFormat = field.CollectionFormatValue is { } value
            ? $"{InlineRequestEmission.CollectionFormatCast}{value}"
            : Emitter.NullLiteral;
        AppendFormNode(
            sb,
            node,
            valueLocal,
            in key,
            new(field.Format, collectionFormat, field.NestedDelimiter ?? scope.Delimiter, field.CollectionFormatValue == MultiCollectionFormatValue),
            in context,
            indent);
    }

    /// <summary>Appends the entries a non-null value of any shape contributes.</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="node">The value's shape.</param>
    /// <param name="valueExpr">The expression of the non-null value.</param>
    /// <param name="key">The key the value is added under.</param>
    /// <param name="rendering">How the value renders and how its children's keys compose.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="indent">The statement indentation.</param>
    internal static void AppendFormNode(
        PooledStringBuilder sb,
        FormValueNode node,
        string valueExpr,
        in FormKey key,
        in FormValueRendering rendering,
        in FormEmissionContext context,
        string indent)
    {
        switch (node)
        {
            case { Kind: FormValueKind.Collection }:
                {
                    AppendFormCollection(sb, node, valueExpr, key.Expression, in rendering, in context, indent);
                    break;
                }

            case { Kind: FormValueKind.Dictionary, ValueNode: { } entryNode }:
                {
                    AppendFormDictionary(sb, entryNode, Unwrap(node, valueExpr), key.Expression, in rendering, in context, indent);
                    break;
                }

            case { Kind: FormValueKind.Object }:
                {
                    AppendFormObject(sb, node, valueExpr, in key, in rendering, in context, indent);
                    break;
                }

            case { ElementFormat: { } elementFormat }:
                {
                    AppendFormEntryAdd(sb, in context, indent, key.Expression, BuildFormValueExpression(elementFormat, valueExpr, rendering.Format, in context));
                    break;
                }
        }
    }

    /// <summary>Appends the entries of a nested object, guarding on its run-time type when it can be derived from.</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="node">The object's shape.</param>
    /// <param name="valueExpr">The expression of the non-null object.</param>
    /// <param name="key">The key the object's properties are composed under.</param>
    /// <param name="rendering">How the properties' keys compose.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="indent">The statement indentation.</param>
    internal static void AppendFormObject(
        PooledStringBuilder sb,
        FormValueNode node,
        string valueExpr,
        in FormKey key,
        in FormValueRendering rendering,
        in FormEmissionContext context,
        string indent)
    {
        var bodyIndent = indent;
        if (node.PolymorphicTypeName is { } typeName)
        {
            bodyIndent = $"{indent}    ";
            _ = sb.Append(indent).Append("if (").Append(valueExpr).Append(".GetType() == typeof(").Append(typeName).AppendLine("))")
                .Append(indent).AppendLine("{");
        }

        // A key that is a literal for every key formatter is used in place; any other key is computed once into a local.
        var parentKey = key.Expression;
        if (!key.IsLiteral)
        {
            parentKey = context.Site.Locals.New(KeyLocalName);
            _ = sb.Append(bodyIndent).Append("var ").Append(parentKey).Append(" = ").Append(key.Expression).AppendLine(";");
        }

        // An object node always carries its fields; the parser builds it from them.
        AppendFormFields(
            sb,
            node.Fields ?? [],
            in context,
            new(Unwrap(node, valueExpr), parentKey, rendering.Delimiter, bodyIndent, key.Constant, key.IsLiteral));

        if (node.PolymorphicTypeName is null)
        {
            return;
        }

        _ = sb.Append(indent).AppendLine("}")
            .Append(indent).AppendLine("else")
            .Append(indent).AppendLine("{")
            .Append(indent).Append("    ").Append(context.ExactLocal).AppendLine(" = false;")
            .Append(indent).AppendLine("}");
    }

    /// <summary>Appends the statements rendering each element of a collection and adding them per the collection format.</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="node">The collection's shape.</param>
    /// <param name="valueExpr">The expression of the non-null collection.</param>
    /// <param name="keyExpr">The key the elements are added under.</param>
    /// <param name="rendering">How the collection renders.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="indent">The statement indentation.</param>
    internal static void AppendFormCollection(
        PooledStringBuilder sb,
        FormValueNode node,
        string valueExpr,
        string keyExpr,
        in FormValueRendering rendering,
        in FormEmissionContext context,
        string indent)
    {
        var locals = context.Site.Locals;
        var keyLocal = locals.New(KeyLocalName);
        var itemLocal = locals.New("______formItem");
        var collection = Unwrap(node, valueExpr);
        var entries = context.Site.EntriesLocal;

        // Each element is rendered straight into the entry list under the key, which is already the repeated form.
        _ = sb.Append(indent).Append("var ").Append(keyLocal).Append(" = ").Append(keyExpr).AppendLine(";");
        var startLocal = rendering.RepeatsElements ? null : locals.New("______formStart");
        if (startLocal is not null)
        {
            _ = sb.Append(indent).Append("var ").Append(startLocal).Append(" = ").Append(entries).AppendLine(".Count;");
        }

        _ = sb.Append(indent).Append("foreach (var ").Append(itemLocal).Append(" in ").Append(collection).AppendLine(")")
            .Append(indent).AppendLine("{");
        AppendFormEntryAdd(sb, in context, $"{indent}    ", keyLocal, BuildFormElementExpression(node, itemLocal, rendering.Format, in context));
        _ = sb.Append(indent).AppendLine("}");

        // A field declared as repeated is finished; any other format is only known per request, so the runner joins the entries when it is not repeated.
        if (startLocal is null)
        {
            return;
        }

        _ = sb.Append(indent).Append("global::Refit.GeneratedRequestRunner.AddFormCollection(")
            .Append(entries).Append(", ").Append(startLocal).Append(", ").Append(keyLocal).Append(", ").Append(collection).Append(", ")
            .Append(LiteralEmissionHelpers.ToNullableCSharpStringLiteral(rendering.Format)).Append(", ")
            .Append(rendering.CollectionFormat).Append(", ").Append(context.Emission.SettingsLocal).AppendLine(");");
    }

    /// <summary>Appends the loop adding one group of entries per dictionary entry, keyed under the dictionary's key.</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="entryNode">The shape of the dictionary's values.</param>
    /// <param name="dictionaryExpr">The expression of the non-null dictionary, unwrapped from any nullable value.</param>
    /// <param name="keyExpr">The key the entries are composed under.</param>
    /// <param name="rendering">How the dictionary's entries compose their keys.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="indent">The statement indentation.</param>
    internal static void AppendFormDictionary(
        PooledStringBuilder sb,
        FormValueNode entryNode,
        string dictionaryExpr,
        string keyExpr,
        in FormValueRendering rendering,
        in FormEmissionContext context,
        string indent)
    {
        var locals = context.Site.Locals;
        var keyLocal = locals.New(KeyLocalName);
        var entryLocal = locals.New("______formEntry");
        var entryValueLocal = locals.New("______formEntryValue");
        var entryKeyLocal = locals.New("______formEntryKey");
        var entryIndent = $"{indent}    ";

        _ = sb.Append(indent).Append("var ").Append(keyLocal).Append(" = ").Append(keyExpr).AppendLine(";")
            .Append(indent).Append("foreach (var ").Append(entryLocal).Append(" in ").Append(dictionaryExpr).AppendLine(")")
            .Append(indent).AppendLine("{")
            .Append(entryIndent).Append("var ").Append(entryValueLocal).Append(" = ").Append(entryLocal).AppendLine(".Value;");

        // A null entry value is skipped, as the run-time form map skips it.
        var valueIndent = entryIndent;
        if (entryNode.CanBeNull)
        {
            valueIndent = $"{entryIndent}    ";
            _ = sb.Append(entryIndent).Append("if (").Append(entryValueLocal).AppendLine(" != null)")
                .Append(entryIndent).AppendLine("{");
        }

        _ = sb.Append(valueIndent).Append("var ").Append(entryKeyLocal).Append(" = ").Append(keyLocal).Append(" + ")
            .Append(Emitter.ToCSharpStringLiteral(rendering.Delimiter)).Append(" + ").Append(entryLocal).AppendLine(".Key.ToString();");
        AppendFormNode(sb, entryNode, entryValueLocal, new(entryKeyLocal, null, false), new(null, Emitter.NullLiteral, rendering.Delimiter, false), in context, valueIndent);

        if (entryNode.CanBeNull)
        {
            _ = sb.Append(entryIndent).AppendLine("}");
        }

        _ = sb.Append(indent).AppendLine("}");
    }

    /// <summary>Builds the key expression of one field: its name, composed under the parent key when nested.</summary>
    /// <param name="field">The form field descriptor.</param>
    /// <param name="scope">Where the field is read from and how its key composes.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <returns>The key, with its compile-time text when the generator can compose it.</returns>
    /// <remarks>
    /// An explicit <c>[AliasAs]</c> or <c>[Query]</c> name bypasses the key formatter, so it is a literal. A CLR name is
    /// the key only under the default key formatter, so a nested key composed from one is a literal chosen per request
    /// by the key-folding local, with the run-time composition as the other branch.
    /// </remarks>
    internal static FormKey BuildFormFieldKey(FormFieldModel field, in FormFieldScope scope, in FormEmissionContext context)
    {
        var name = BuildFormFieldName(field, context.Emission.SettingsLocal);
        if (scope.ParentKey is null)
        {
            return name;
        }

        var composed = $"{scope.ParentKey} + {Emitter.ToCSharpStringLiteral(scope.Delimiter)} + {name.Expression}";
        if (scope.ParentConstant is null || name.Constant is null)
        {
            return new(composed, null, false);
        }

        var constant = scope.ParentConstant + scope.Delimiter + name.Constant;
        var literal = Emitter.ToCSharpStringLiteral(constant);
        if (scope.ParentIsLiteral && name.IsLiteral)
        {
            return new(literal, constant, true);
        }

        context.KeyFolding.IsUsed = true;
        return new($"{context.KeyFolding.Local} ? {literal} : {composed}", constant, false);
    }

    /// <summary>Builds the name of one field on its own, before it is composed under a parent key.</summary>
    /// <param name="field">The form field descriptor.</param>
    /// <param name="settingsLocal">The settings local name.</param>
    /// <returns>The name, with its compile-time text unless the content serializer's name style chooses it per request.</returns>
    internal static FormKey BuildFormFieldName(FormFieldModel field, string settingsLocal)
    {
        if (field.ExplicitName is { } explicitName)
        {
            var constant = field.PrefixSegment + explicitName;
            return new(Emitter.ToCSharpStringLiteral(constant), constant, true);
        }

        var hasSerializerName = field.JsonName is not null || field.NewtonsoftName is not null || field.XmlName is not null;
        var expression = BodyContentEmission.BuildFormKeyExpression(
            field,
            settingsLocal,
            Emitter.ToCSharpStringLiteral(field.PropertyName),
            Emitter.NullLiteral,
            LiteralEmissionHelpers.ToNullableCSharpStringLiteral(field.PrefixSegment));

        return new(expression, hasSerializerName ? null : field.PrefixSegment + field.PropertyName, false);
    }

    /// <summary>Builds the rendering expression of one scalar value, matching the configured form formatter.</summary>
    /// <param name="valueFormat">The value's rendering strategy.</param>
    /// <param name="valueLocal">The non-null value expression.</param>
    /// <param name="format">The value format string, or <see langword="null"/>.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <returns>The rendering expression, branching to the formatter when it is customized.</returns>
    internal static string BuildFormValueExpression(
        InlineValueFormatModel valueFormat,
        string valueLocal,
        string? format,
        in FormEmissionContext context)
    {
        var emission = context.Emission;
        var formatterExpression =
            $"{emission.SettingsLocal}.FormUrlEncodedParameterFormatter.Format({valueLocal}, {LiteralEmissionHelpers.ToNullableCSharpStringLiteral(format)})";
        var fastExpression = QueryValueEmission.BuildInlineFormatExpression(valueLocal, valueFormat, emission);
        return $"{emission.UseDefaultFormFormattingLocal} ? ({fastExpression}) : {formatterExpression}";
    }

    /// <summary>Builds the rendering expression of one collection element, which may be <see langword="null"/>.</summary>
    /// <param name="node">The collection's shape.</param>
    /// <param name="itemLocal">The element local.</param>
    /// <param name="format">The value format string, or <see langword="null"/>.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <returns>The rendering expression.</returns>
    internal static string BuildFormElementExpression(
        FormValueNode node,
        string itemLocal,
        string? format,
        in FormEmissionContext context)
    {
        var emission = context.Emission;
        var formatterExpression =
            $"{emission.SettingsLocal}.FormUrlEncodedParameterFormatter.Format({itemLocal}, {LiteralEmissionHelpers.ToNullableCSharpStringLiteral(format)})";
        var fastExpression = node.ElementFormat is { } elementFormat
            ? QueryValueEmission.BuildInlineFormatExpression(itemLocal, elementFormat, emission)
            : null;
        if (fastExpression is null)
        {
            return formatterExpression;
        }

        // A null element renders as null on the fast path, as the formatter renders it.
        if (node.ElementCanBeNull && fastExpression != itemLocal)
        {
            fastExpression = $"{itemLocal} == null ? null : {fastExpression}";
        }

        return $"{emission.UseDefaultFormFormattingLocal} ? ({fastExpression}) : {formatterExpression}";
    }

    /// <summary>Appends one entry-list <c>Add</c> using an explicit <c>KeyValuePair</c> construction (no C# 9 target-typed new).</summary>
    /// <param name="sb">The statement builder.</param>
    /// <param name="context">The shared locals, fragments and helper state of the enclosing body.</param>
    /// <param name="indent">The statement indentation.</param>
    /// <param name="keyExpr">The field key expression.</param>
    /// <param name="valueExpr">The field value expression.</param>
    internal static void AppendFormEntryAdd(PooledStringBuilder sb, in FormEmissionContext context, string indent, string keyExpr, string valueExpr) =>
        _ = sb.Append(indent).Append(context.Site.EntriesLocal).Append(".Add(").Append(context.Site.KvpNew)
            .Append('(').Append(keyExpr).Append(", ").Append(valueExpr).AppendLine("));");

    /// <summary>Determines whether an unrolled form body has at least one value with a reflection-free fast path.</summary>
    /// <param name="bodyParameter">The body parameter model, or null when the method has no body.</param>
    /// <returns><see langword="true"/> when a value renders through the default-form-formatting branch, so the generated
    /// method must declare that branch local.</returns>
    internal static bool FormBodyHasFastPath(
        RequestParameterModel? bodyParameter) =>
        bodyParameter is { Body: { BodySerializationMethod: "UrlEncoded", FormFields: { } fields } } && FieldsHaveFastPath(fields);

    /// <summary>Determines whether any field, at any depth, renders through a fast path.</summary>
    /// <param name="fields">The field descriptors.</param>
    /// <returns><see langword="true"/> when a field has a fast path.</returns>
    internal static bool FieldsHaveFastPath(FormFieldModel[] fields)
    {
        foreach (var field in fields)
        {
            // A scalar field always has a fast path; any other shape has one when something inside it does.
            if (field.Node is not { } node || NodeHasFastPath(node))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether a value of any shape renders through a fast path.</summary>
    /// <param name="node">The value's shape.</param>
    /// <returns><see langword="true"/> when the value, an element or an entry has a fast path.</returns>
    internal static bool NodeHasFastPath(FormValueNode node) =>
        node switch
        {
            { Kind: FormValueKind.Collection } => node.ElementFormat is not null,
            { Kind: FormValueKind.Dictionary, ValueNode: { } valueNode } => NodeHasFastPath(valueNode),
            { Kind: FormValueKind.Object, Fields: { } objectFields } => FieldsHaveFastPath(objectFields),
            _ => true
        };

    /// <summary>Gets the expression of a value with a <c>Nullable&lt;T&gt;</c> unwrapped.</summary>
    /// <param name="node">The value's shape.</param>
    /// <param name="valueExpr">The value expression.</param>
    /// <returns>The expression of the underlying value.</returns>
    internal static string Unwrap(FormValueNode node, string valueExpr) =>
        node.IsNullableValueType ? valueExpr + QueryParameterEmission.NullableValueAccess : valueExpr;

    /// <summary>The shared locals, fragments and helper state used to emit one unrolled form body.</summary>
    /// <param name="Site">The body expression, entry list, indentation and unique local names.</param>
    /// <param name="Emission">The shared emission locals and helper state.</param>
    /// <param name="ExactLocal">The local that turns false when a nested value has a run-time type other than its declared one,
    /// or <see langword="null"/> when no nested value needs the check.</param>
    /// <param name="KeyFolding">The local that selects compile-time nested keys, and whether any key uses it.</param>
    internal readonly record struct FormEmissionContext(
        InlineRequestEmission.FormUnrollSite Site,
        QueryParameterEmission.InlineValueEmission Emission,
        string? ExactLocal,
        FormKeyFolding KeyFolding);

    /// <summary>Where an object's fields are read from and how their keys compose.</summary>
    /// <param name="AccessExpr">The expression of the object whose properties are read.</param>
    /// <param name="ParentKey">The expression of the parent key, or <see langword="null"/> at the top level.</param>
    /// <param name="Delimiter">The delimiter placed between the parent key and a field name.</param>
    /// <param name="Indentation">The indentation of the statements emitted for the fields.</param>
    /// <param name="ParentConstant">The parent key's compile-time text (empty at the top level), or <see langword="null"/> when it is only known per request.</param>
    /// <param name="ParentIsLiteral">Whether <paramref name="ParentConstant"/> holds for every key formatter.</param>
    internal readonly record struct FormFieldScope(
        string AccessExpr,
        string? ParentKey,
        string Delimiter,
        string Indentation,
        string? ParentConstant,
        bool ParentIsLiteral);

    /// <summary>The key of one form value.</summary>
    /// <param name="Expression">The expression that evaluates to the key.</param>
    /// <param name="Constant">The key's text under the default key formatter, or <see langword="null"/> when it is only known per request.</param>
    /// <param name="IsLiteral">Whether <paramref name="Expression"/> is the literal <paramref name="Constant"/>, which holds for every key formatter.</param>
    internal readonly record struct FormKey(string Expression, string? Constant, bool IsLiteral);

    /// <summary>How a form value renders and how its children's keys compose.</summary>
    /// <param name="Format">The <c>[Query(Format)]</c> value format, or <see langword="null"/>.</param>
    /// <param name="CollectionFormat">The collection format expression: an explicit cast or <c>null</c> for the settings default.</param>
    /// <param name="Delimiter">The delimiter composing the keys of the value's children.</param>
    /// <param name="RepeatsElements">Whether the field declares <c>CollectionFormat.Multi</c>, so a collection repeats its key per element.</param>
    internal readonly record struct FormValueRendering(string? Format, string CollectionFormat, string Delimiter, bool RepeatsElements);

    /// <summary>The local that tells generated code the key formatter is the default, declared only when a key uses it.</summary>
    /// <param name="local">The local name.</param>
    internal sealed class FormKeyFolding(string local)
    {
        /// <summary>Gets the local name.</summary>
        public string Local { get; } = local;

        /// <summary>Gets or sets a value indicating whether any emitted key reads the local.</summary>
        public bool IsUsed { get; set; }
    }
}
