// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Generator;

/// <summary>Emits the cached HTTP method field for the inline path.</summary>
internal static class HttpMethodFieldEmission
{
    /// <summary>Resolves the HTTP method expression, caching a custom verb in a static field.</summary>
    /// <param name="request">The parsed request model.</param>
    /// <param name="uniqueNames">The interface-scope unique name builder.</param>
    /// <returns>The static field source (empty for a known verb) and the method expression to use.</returns>
    /// <remarks>A known verb resolves to a framework-cached <see cref="System.Net.Http.HttpMethod"/> singleton. A custom
    /// verb otherwise constructs a new instance on every call; caching it in a static field matches the reflection
    /// builder, which reads the verb from the attribute once per method.</remarks>
    internal static (string Source, string Expression) BuildHttpMethodField(
        in RequestModel request,
        UniqueNameBuilder uniqueNames)
    {
        var expression = LiteralEmissionHelpers.ToHttpMethodExpression(request.HttpMethod);
        if (!expression.StartsWith("new ", StringComparison.Ordinal))
        {
            return (string.Empty, expression);
        }

        var fieldName = uniqueNames.New("______httpMethod");
        var memberIndent = SpanBufferEmission.Indent(Emitter.MethodMemberIndentation);
        var source = $$"""


            {{memberIndent}}/// <summary>Cached custom HTTP method, allocated once instead of per request.</summary>
            {{memberIndent}}private static readonly global::System.Net.Http.HttpMethod {{fieldName}} = {{expression}};
            """;
        return (source, fieldName);
    }
}
