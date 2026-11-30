// Copyright (c) 2019-2026 ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit;

/// <summary>Builds the error raised when no source-generated implementation exists for a Refit interface.</summary>
internal static class MissingGeneratedClient
{
    /// <summary>Creates the exception thrown when no source-generated implementation is available.</summary>
    /// <param name="refitInterfaceType">The Refit interface type.</param>
    /// <returns>The generated-client exception.</returns>
    internal static InvalidOperationException CreateException(Type refitInterfaceType)
    {
        var message = string.Concat(
            refitInterfaceType.Name,
            " doesn't look like a Refit interface. Make sure it has at least one method with a Refit HTTP method attribute, ",
            "the Refit source generator is installed in the project, and your build produced the generated client. ",
            "For Native AOT or trimmed apps, prefer generated clients plus source-generated System.Text.Json metadata.");

        return new(message);
    }
}
