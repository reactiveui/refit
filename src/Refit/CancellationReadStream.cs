// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if !NET6_0_OR_GREATER
namespace Refit;

/// <summary>Passes request cancellation through the legacy StreamReader read overload.</summary>
/// <param name="stream">The response stream.</param>
/// <param name="requestToken">The request token.</param>
internal sealed class CancellationReadStream(Stream stream, CancellationToken requestToken) : DelegatingStream(stream, ownsInnerStream: false)
{
    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        InnerStream.ReadAsync(buffer, offset, count, requestToken);
}
#endif
