// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Verifies only the bounded prefix of the error body is captured.</summary>
public sealed class ErrorBodyPrefixStreamTests
{
    /// <summary>Verifies writes stop retaining bytes at the configured limit.</summary>
    /// <param name="synchronous">Whether to write synchronously instead of using the asynchronous overload.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Write_OverLimit_RetainsOnlyThePrefix(bool synchronous, CancellationToken cancellationToken)
    {
        var expected = "prefix"u8.ToArray();
        var bytes = "prefix and more"u8.ToArray();
        await using var stream = new ErrorBodyPrefixStream(expected.Length, cancellationToken);
        if (synchronous)
        {
            stream.Write(bytes.AsSpan());
        }
        else
        {
            await stream.WriteAsync(bytes, cancellationToken);
        }

        await Assert.That(stream.ToArray()).IsEquivalentTo(expected);
    }

    /// <summary>Verifies copying buffered HTTP content, which writes through the array overload, keeps only the prefix.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CopyFromContent_OverLimit_RetainsOnlyThePrefix(CancellationToken cancellationToken)
    {
        var expected = "prefix"u8.ToArray();
        using var content = new ByteArrayContent("prefix and more"u8.ToArray());
        await using var stream = new ErrorBodyPrefixStream(expected.Length, cancellationToken);

        await content.CopyToAsync(stream, cancellationToken);

        await Assert.That(stream.ToArray()).IsEquivalentTo(expected);
    }
}
