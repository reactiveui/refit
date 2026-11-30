// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Xml.Linq;
using CsCheck;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Refit.Generator;

namespace Refit.GeneratorTests;

/// <summary>Checks that emitted literals preserve source values when parsed by the compiler.</summary>
public sealed class EmitterTests
{
    /// <summary>Gets text containing characters with special meaning to the C# lexer.</summary>
    private static Gen<string> LiteralTextGen { get; } = Gen.OneOf(Gen.Char, Gen.OneOf('"', '\\', '\0', '\n', '\r', '\u0085', '\u2028', '\u2029', '{', '}', '\uD800', '\uDFFF'))
        .Array[0, 30].Select(static chars => new string(chars));

    /// <summary>Verifies a regular C# literal keeps all UTF-16 code units when the generated source is written as UTF-8.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ToCSharpStringLiteral_AnyText_RoundTripsThroughUtf8() =>
        LiteralTextGen.SampleAsync(static async value =>
        {
            var literal = Emitter.ToCSharpStringLiteral(value);
            var source = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(literal));
            var expression = SyntaxFactory.ParseExpression(source);

            await Assert.That(expression.ContainsDiagnostics).IsFalse();
            await Assert.That(((LiteralExpressionSyntax)expression).Token.ValueText).IsEqualTo(value);
            await Assert.That(Emitter.NeedsCSharpEscaping(value)).IsEqualTo(value.Any(static c => LiteralEmissionHelpers.EscapeSequence(c) is not null));
            if (!Emitter.NeedsCSharpEscaping(value))
            {
                await Assert.That(literal).IsEqualTo($"\"{value}\"");
            }
        });

    /// <summary>Verifies interpolation-sensitive characters become text instead of opening an interpolation.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task AppendEscapedCharacter_InterpolatedLiteral_PreservesText() =>
        LiteralTextGen.SampleAsync(static async value =>
        {
            var builder = new PooledStringBuilder(value.Length).Append("$\"");
            foreach (var c in value)
            {
                LiteralEmissionHelpers.AppendEscapedCharacter(builder, c, true);
            }

            var syntax = (InterpolatedStringExpressionSyntax)SyntaxFactory.ParseExpression(builder.Append('"').ToString());
            await Assert.That(syntax.ContainsDiagnostics).IsFalse();
            await Assert.That(syntax.Contents.All(static content => content is InterpolatedStringTextSyntax)).IsTrue();
            var text = string.Concat(syntax.Contents.Cast<InterpolatedStringTextSyntax>().Select(static content => content.TextToken.ValueText));

            // Roslyn leaves doubled interpolation braces in this token; the compiler unescapes them when binding.
            await Assert.That(text.Replace("{{", "{", StringComparison.Ordinal).Replace("}}", "}", StringComparison.Ordinal)).IsEqualTo(value);
        });

    /// <summary>Verifies XML metacharacters stay text and do not create markup.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ToXmlDocumentationText_XmlCharacters_PreservesInnerText() =>
        Gen.OneOf('a', 'é', '<', '>', '&', '\'', '"', '\n', '\t').Array[0, 50].SampleAsync(static async chars =>
        {
            var text = new string(chars);
            var element = XElement.Parse($"<summary>{Emitter.ToXmlDocumentationText(text)}</summary>", LoadOptions.PreserveWhitespace);

            await Assert.That(element.Value).IsEqualTo(text);
            await Assert.That(element.HasElements).IsFalse();
        });

    /// <summary>Verifies generated source compiles when route, header and alias strings need escaping.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Generate_AttributeText_CompilesEmittedClient() =>
        Gen.OneOf(Gen.Char[' ', '~'], Gen.OneOf('"', '\\', 'é', '日', '{', '}')).Array[0, 12].SampleAsync(
            static async chars =>
            {
                var text = new string(chars);
                var route = SymbolDisplay.FormatLiteral($"/items/{Uri.EscapeDataString(text)}", true);
                var header = SymbolDisplay.FormatLiteral($"X-Value: {text}", true);
                var alias = SymbolDisplay.FormatLiteral($"arg{text}", true);

                var errors = Fixture.GenerateErrorsForBody($"[Get({route})] [Headers({header})] Task<string> Read([AliasAs({alias})] string arg);", true);

                await Assert.That(errors).IsEmpty();
            },
            iter: 12);
}
