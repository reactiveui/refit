// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks streamed fixtures reconstruct exactly the records released in each format.</summary>
public sealed partial class StreamingReplyTests
{
    /// <summary>Verifies stream sources and prepared replies preserve record order and escaped text.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(30_000)]
    public Task StreamReplies_AllFramings_RoundTripThroughGeneratedClient(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Enum<StreamingContentFormat>(), Gen.Bool, Gen.Select(Gen.Int, Gen.OneOf('a', 'é', '日', '\n', '\r', '"', '\\').Array[0, 12]).Array[0, 10])
            .SampleAsync(async (format, prepared, rows) =>
            {
                var users = rows.Select(static row => new User(row.Item1, new string(row.Item2))).ToArray();
                var reply = MakeStreamReply(format, prepared, users);
                using var stub = new StubHttp { { Route.Get(StreamTemplate), reply } };
                using var client = HttpClientTestFactory.Create(stub, new(BaseUrl));
                var api = RestService.ForGenerated<IUserApi>(client);

                var received = await CollectAsync(api.StreamUsersAsync(cancellationToken));

                await Assert.That(received.SequenceEqual(users)).IsTrue();
            });

    /// <summary>Builds either a prepared or a progressively supplied response in the requested format.</summary>
    /// <param name="format">The streaming frame format.</param>
    /// <param name="prepared">Whether to use a prepared reply when one is available.</param>
    /// <param name="users">The typed payloads.</param>
    /// <returns>The stub reply.</returns>
    private static StubResponse MakeStreamReply(StreamingContentFormat format, bool prepared, User[] users)
    {
        if (prepared && format == StreamingContentFormat.JsonLines)
        {
            return Reply.JsonLines(users);
        }

        if (prepared && format == StreamingContentFormat.ServerSentEvents)
        {
            return Reply.ServerSentEvents(users);
        }

        var source = new StreamSource(format);
        foreach (var user in users)
        {
            source.Release(user);
        }

        source.Complete();
        return Reply.Stream(source);
    }
}
