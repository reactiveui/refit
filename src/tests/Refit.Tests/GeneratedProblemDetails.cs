// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;
using CsCheck;

namespace Refit.Tests;

/// <summary>A randomly generated RFC 7807 document, with the JSON that writes it and the values a reader should recover.</summary>
/// <param name="Type">The type member, or <see langword="null"/>.</param>
/// <param name="Title">The title member, or <see langword="null"/>.</param>
/// <param name="Status">The status member, or <see langword="null"/> to leave it out.</param>
/// <param name="Detail">The detail member, or <see langword="null"/>.</param>
/// <param name="Instance">The instance member, or <see langword="null"/>.</param>
/// <param name="Errors">The validation errors by field.</param>
/// <param name="Extensions">The extension members, which are bool, long, double or string values.</param>
/// <param name="CaseMode">How the known member names are cased: zero lower, one upper, two as written.</param>
internal sealed record GeneratedProblemDetails(
    string? Type,
    string? Title,
    int? Status,
    string? Detail,
    string? Instance,
    Dictionary<string, string[]> Errors,
    Dictionary<string, object> Extensions,
    int CaseMode)
{
    /// <summary>The lower-case name of the type member.</summary>
    private const string TypeMember = "type";

    /// <summary>The lower-case name of the title member.</summary>
    private const string TitleMember = "title";

    /// <summary>The lower-case name of the status member.</summary>
    private const string StatusMember = "status";

    /// <summary>The lower-case name of the detail member.</summary>
    private const string DetailMember = "detail";

    /// <summary>The lower-case name of the instance member.</summary>
    private const string InstanceMember = "instance";

    /// <summary>The lower-case name of the errors member.</summary>
    private const string ErrorsMember = "errors";

    /// <summary>The fraction added to a whole number to make a value that is not an integer.</summary>
    private const double Half = 0.5;

    /// <summary>The most entries a generated map holds.</summary>
    private const int MaxEntries = 4;

    /// <summary>The case mode that writes member names in lower case.</summary>
    private const int LowerCaseMode = 0;

    /// <summary>The case mode that writes member names in upper case.</summary>
    private const int UpperCaseMode = 1;

    /// <summary>The highest case mode.</summary>
    private const int HighestCaseMode = 2;

    /// <summary>The largest magnitude of the whole part of a generated fractional extension value.</summary>
    private const int FractionRange = 1000;

    /// <summary>Gets a generator of text, including multi-byte characters and surrogate pairs, that is valid in JSON and UTF-8.</summary>
    internal static Gen<string> TextGen { get; } =
        Gen.OneOf(
            Gen.Char[' ', '~'].Select(static character => character.ToString()),
            Gen.Char['¡', '⿿'].Select(static character => character.ToString()),
            Gen.OneOf("\U0001F600", "\U0001F9EA")).List[0, 12].Select(Combine);

    /// <summary>Gets a generator of documents.</summary>
    internal static Gen<GeneratedProblemDetails> Generator { get; } = Build();

    /// <summary>Writes the document as JSON.</summary>
    /// <returns>The JSON text.</returns>
    internal string ToJson()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            writer.WriteStartObject();
            writer.WriteString(Name(TypeMember), Type);
            writer.WriteString(Name(TitleMember), Title);
            if (Status is { } code)
            {
                writer.WriteNumber(Name(StatusMember), code);
            }

            writer.WriteString(Name(DetailMember), Detail);
            writer.WriteString(Name(InstanceMember), Instance);
            WriteErrors(writer);
            WriteExtensions(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Builds the generator.</summary>
    /// <returns>The generator.</returns>
    private static Gen<GeneratedProblemDetails> Build()
    {
        var labels = Gen.Char['a', 'z'].Array[1, 6].Select(static characters => new string(characters));
        var optionalText = Gen.Select(Gen.Bool, TextGen, static (isNull, text) => isNull ? null : text);
        var errors = Gen.Dictionary(labels, TextGen.Array[0, MaxEntries])[0, MaxEntries];
        var fraction = Gen.Int[-FractionRange, FractionRange].Select(static whole => (object)(whole + Half));
        var extensionValue = Gen.OneOf(
            Gen.Bool.Select(static value => (object)value),
            Gen.Long.Select(static value => (object)value),
            fraction,
            labels.Select(static value => (object)value));
        var extensions = Gen.Dictionary(labels.Select(static label => $"x-{label}"), extensionValue)[0, MaxEntries];
        var statuses = Gen.Select(Gen.Bool, Gen.Int, static (absent, value) => absent ? null : (int?)value);

        return Gen.Select(optionalText, optionalText, statuses, optionalText, optionalText, errors, extensions, Gen.Int[LowerCaseMode, HighestCaseMode])
            .Select(static (type, title, status, detail, instance, errorMap, extensionMap, caseMode) =>
                new GeneratedProblemDetails(type, title, status, detail, instance, new(errorMap), new(extensionMap), caseMode));
    }

    /// <summary>Joins text parts into one string.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The joined text.</returns>
    private static string Combine(List<string> parts) => string.Concat(parts);

    /// <summary>Applies the case mode to a member name.</summary>
    /// <param name="name">The lower-case member name.</param>
    /// <returns>The name as written.</returns>
    private string Name(string name)
    {
        if (CaseMode == LowerCaseMode)
        {
            return name;
        }

        return CaseMode == UpperCaseMode ? name.ToUpperInvariant() : char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>Writes the errors member.</summary>
    /// <param name="writer">The writer.</param>
    private void WriteErrors(Utf8JsonWriter writer)
    {
        writer.WriteStartObject(Name(ErrorsMember));
        foreach (var (field, messages) in Errors)
        {
            writer.WriteStartArray(field);
            foreach (var message in messages)
            {
                writer.WriteStringValue(message);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes the extension members.</summary>
    /// <param name="writer">The writer.</param>
    private void WriteExtensions(Utf8JsonWriter writer)
    {
        foreach (var (name, value) in Extensions)
        {
            writer.WritePropertyName(name);
            if (value is bool flag)
            {
                writer.WriteBooleanValue(flag);
            }
            else if (value is long integer)
            {
                writer.WriteNumberValue(integer);
            }
            else if (value is double fractional)
            {
                writer.WriteNumberValue(fractional);
            }
            else
            {
                writer.WriteStringValue((string)value);
            }
        }
    }
}
