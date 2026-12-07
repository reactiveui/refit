// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit;

/// <summary>Retains only the leading bytes when recovering text from buffered HTTP content.</summary>
/// <param name="maxBytes">The maximum prefix size.</param>
/// <param name="requestToken">A token to cancel the copy.</param>
internal sealed class ErrorBodyPrefixStream(int maxBytes, CancellationToken requestToken) : MemoryStream
{
    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => base.Write(buffer, offset, LimitWrite(count));

#if NET6_0_OR_GREATER
    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer) => base.Write(buffer[..LimitWrite(buffer.Length)]);
#endif

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        base.WriteAsync(buffer, offset, LimitWrite(count), cancellationToken);

#if NET6_0_OR_GREATER
    /// <inheritdoc/>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        base.WriteAsync(buffer[..LimitWrite(buffer.Length)], cancellationToken);
#endif

    /// <summary>Limits a copy to the remaining prefix bytes.</summary>
    /// <param name="count">The number of requested bytes.</param>
    /// <returns>The number of bytes to retain.</returns>
    private int LimitWrite(int count)
    {
        requestToken.ThrowIfCancellationRequested();
        return Math.Min(count, maxBytes - (int)Position);
    }
}
