// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit;

/// <summary>Stateless checks on how a request body is serialized.</summary>
internal static class RequestSerialization
{
    /// <summary>The underlying value of the obsolete <c>BodySerializationMethod.Json</c> member.</summary>
    internal const int ObsoleteJsonBodySerializationMethodValue = 1;

    /// <summary>Determines whether the body should use the legacy JSON enum member.</summary>
    /// <param name="serializationMethod">The body serialization method.</param>
    /// <returns><see langword="true"/> for the legacy JSON value.</returns>
    /// <remarks>Compares the underlying value so callers never name the obsolete member and raise CS0618.</remarks>
    internal static bool IsObsoleteJsonSerializationMethod(BodySerializationMethod serializationMethod) =>
        (int)serializationMethod == ObsoleteJsonBodySerializationMethodValue;

#if NET8_0_OR_GREATER
    /// <summary>Gets the serializer capability that reads and writes with explicit metadata.</summary>
    /// <param name="settings">The Refit settings to use.</param>
    /// <returns>The content serializer as an <see cref="IJsonTypeInfoContentSerializer"/>.</returns>
    /// <exception cref="InvalidOperationException">The content serializer does not accept explicit metadata.</exception>
    internal static IJsonTypeInfoContentSerializer RequireJsonTypeInfoSerializer(RefitSettings settings) =>
        settings.ContentSerializer as IJsonTypeInfoContentSerializer
        ?? throw new InvalidOperationException(
            "A JsonTypeInfo parameter needs a content serializer that implements IJsonTypeInfoContentSerializer, such as SystemTextJsonContentSerializer.");
#endif
}
