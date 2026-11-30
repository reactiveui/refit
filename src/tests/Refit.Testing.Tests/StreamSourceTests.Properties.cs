// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks stream releases are delivered in first-in first-out order before the terminal state.</summary>
public sealed partial class StreamSourceTests
{
    /// <summary>The ways a streaming source can end.</summary>
    private enum StreamEnd
    {
        /// <summary>Completes normally.</summary>
        Complete = 0,
        /// <summary>Throws the supplied exception.</summary>
        Failure = 1,
        /// <summary>Throws a transport error.</summary>
        Disconnect = 2,
    }

    /// <summary>Verifies typed and raw releases precede completion, failure or disconnect.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(30_000)]
    public Task Releases_MixedChunks_PreserveQueueOrderAndTermination(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Select(Gen.Int, Gen.OneOf(' ', 'é', '日', '\n', 'x').Array[1, 12], Gen.Bool).Array[0, 8], Gen.Enum<StreamEnd>())
            .SampleAsync(async (releases, end) =>
            {
                var source = new StreamSource(StreamingContentFormat.JsonLines);
                var expected = new List<byte[]>();
                using var content = source.CreateContent(new SystemTextJsonContentSerializer());
                foreach (var (value, chars, asBytes) in releases)
                {
                    source.Release(value);
                    expected.Add(Encoding.UTF8.GetBytes($"{value.ToString(CultureInfo.InvariantCulture)}\n"));
                    var text = new string(chars);
                    var bytes = Encoding.UTF8.GetBytes(text);
                    if (asBytes)
                    {
                        source.ReleaseBytes(bytes);
                    }
                    else
                    {
                        source.ReleaseText(text);
                    }

                    expected.Add(bytes);
                }

                var failure = new InvalidOperationException("Scripted streaming failure");
                EndStream(source, end, failure);
                await Assert.That(() => source.ReleaseText("past the end")).Throws<InvalidOperationException>();
                foreach (var bytes in expected)
                {
                    var actual = await source.ReadChunkAsync(cancellationToken);
                    await Assert.That(actual is not null && actual.SequenceEqual(bytes)).IsTrue();
                }

                await AssertStreamEndAsync(source, end, failure, cancellationToken);
            });

    /// <summary>Appends the modeled terminal state to the queue.</summary>
    /// <param name="source">The source under test.</param>
    /// <param name="end">How the source ends.</param>
    /// <param name="failure">The exception used for an explicit failure.</param>
    private static void EndStream(StreamSource source, StreamEnd end, Exception failure)
    {
        if (end == StreamEnd.Failure)
        {
            source.Fail(failure);
        }
        else if (end == StreamEnd.Disconnect)
        {
            source.Disconnect();
        }
        else
        {
            source.Complete();
        }
    }

    /// <summary>Checks the next read sees the terminal outcome.</summary>
    /// <param name="source">The source under test.</param>
    /// <param name="end">How the source ends.</param>
    /// <param name="failure">The specified failure, when used.</param>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertStreamEndAsync(StreamSource source, StreamEnd end, Exception failure, CancellationToken cancellationToken)
    {
        var read = () => source.ReadChunkAsync(cancellationToken);
        if (end == StreamEnd.Failure)
        {
            var thrown = await Assert.That(read).Throws<InvalidOperationException>();
            await Assert.That(thrown).IsSameReferenceAs(failure);
        }
        else if (end == StreamEnd.Disconnect)
        {
            await Assert.That(read).Throws<HttpIOException>();
        }
        else
        {
            await Assert.That(await read()).IsNull();
        }
    }
}
