// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TextResponseReadStream = Refit.RequestExecutionHelpers.TextResponseReadStream;

namespace Refit.Tests;

/// <summary>Verifies every read path of the stream that bounds text responses.</summary>
public sealed class TextResponseReadStreamTests
{
    /// <summary>The byte limit used by the tests.</summary>
    private const int Limit = 3;

    /// <summary>Verifies synchronous reads return a body that fits and reject one byte more.</summary>
    /// <param name="oversized">Whether the body is one byte over the limit.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_EnforcesTheLimit(bool oversized)
    {
        await using var stream = Create(oversized, CancellationToken.None);
        var buffer = new byte[Limit + 1];

        if (oversized)
        {
            await Assert.That(ReadIntoBuffer).Throws<HttpRequestException>();
        }
        else
        {
            await Assert.That(ReadIntoBuffer()).IsEqualTo(Limit);
        }

        int ReadIntoBuffer() => stream.Read(buffer, 0, buffer.Length);
    }

    /// <summary>Verifies byte-at-a-time reads count each byte and stop at the end of the body.</summary>
    /// <param name="oversized">Whether the body is one byte over the limit.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadByte_EnforcesTheLimit(bool oversized)
    {
        await using var stream = Create(oversized, CancellationToken.None);
        for (var index = 0; index < Limit; index++)
        {
            await Assert.That(stream.ReadByte()).IsEqualTo('a');
        }

        if (oversized)
        {
            await Assert.That(stream.ReadByte).Throws<HttpRequestException>();
        }
        else
        {
            await Assert.That(stream.ReadByte()).IsEqualTo(-1);
        }
    }

    /// <summary>Verifies the array-based asynchronous read applies the same limit.</summary>
    /// <param name="oversized">Whether the body is one byte over the limit.</param>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadAsync_ArrayOverload_EnforcesTheLimit(bool oversized, CancellationToken cancellationToken)
    {
        await using var stream = Create(oversized, cancellationToken);
        var buffer = new byte[Limit + 1];

        // A method group reaches the array overload that older readers call.
        Func<byte[], int, int, CancellationToken, Task<int>> readAsync = stream.ReadAsync;

        if (oversized)
        {
            await Assert.That(async () => await readAsync(buffer, 0, buffer.Length, cancellationToken)).Throws<HttpRequestException>();
        }
        else
        {
            await Assert.That(await readAsync(buffer, 0, buffer.Length, cancellationToken)).IsEqualTo(Limit);
        }
    }

    /// <summary>Verifies synchronous reads observe the request token, which a synchronous caller cannot pass.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task SynchronousReads_CancelledRequest_Throw()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await using var stream = Create(oversized: false, cancellation.Token);
        var buffer = new byte[Limit];

        await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).Throws<OperationCanceledException>();
        await Assert.That(stream.ReadByte).Throws<OperationCanceledException>();
    }

    /// <summary>Creates a bounded stream over a body that fits the limit or is one byte over it.</summary>
    /// <param name="oversized">Whether the body is one byte over the limit.</param>
    /// <param name="requestToken">The request token the stream observes.</param>
    /// <returns>The bounded stream.</returns>
    private static TextResponseReadStream Create(bool oversized, CancellationToken requestToken)
    {
        var body = new byte[oversized ? Limit + 1 : Limit];
        Array.Fill(body, (byte)'a');
        return new(new MemoryStream(body), Limit, requestToken);
    }
}
