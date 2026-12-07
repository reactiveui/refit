// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Refit.Testing;

namespace Refit.Tests;

/// <summary>Tests for interface methods returning <see cref="IAsyncEnumerable{T}"/>.</summary>
public class StreamingResponseTests
{
    /// <summary>The media type used for JSON array streaming responses.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The media type used for server-sent events streaming responses.</summary>
    private const string EventStreamMediaType = "text/event-stream";

    /// <summary>A two-event server-sent events body used by the streaming tests.</summary>
    private const string TwoEventSse = "data: {\"id\":1}\n\ndata: {\"id\":2}\n\n";

    /// <summary>The base address used by the streaming test clients.</summary>
    private const string BaseUrl = "http://foo";

    /// <summary>A three-element JSON array body used by the streaming tests.</summary>
    private const string ThreeItemJson = "[{\"id\":1},{\"id\":2},{\"id\":3}]";

    /// <summary>Expected element id value 2 in streamed payloads.</summary>
    private const int ExpectedId2 = 2;

    /// <summary>Expected element id value 3 in streamed payloads.</summary>
    private const int ExpectedId3 = 3;

    /// <summary>Expected element id value 4 in streamed payloads.</summary>
    private const int ExpectedId4 = 4;

    /// <summary>Expected element id value 5 in streamed payloads.</summary>
    private const int ExpectedId5 = 5;

    /// <summary>Expected element id value 7 in streamed payloads.</summary>
    private const int ExpectedId7 = 7;

    /// <summary>Expected element id value 8 in streamed payloads.</summary>
    private const int ExpectedId8 = 8;

    /// <summary>Expected element id value 10 in streamed payloads.</summary>
    private const int ExpectedId10 = 10;

    /// <summary>Expected element id value 20 in streamed payloads.</summary>
    private const int ExpectedId20 = 20;

    /// <summary>The longest to wait for a notification or closure from a local stream.</summary>
    private static readonly TimeSpan StreamTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Verifies a JSON array response is streamed element by element.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsJsonArrayElements()
    {
        var fixture = CreateFixture(JsonMediaType, ThreeItemJson);

        var ids = new List<int>();
        await foreach (var item in fixture.GetArray())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([1, ExpectedId2, ExpectedId3]);
    }

    /// <summary>Verifies an observable sees the first item while the rest of the response is still withheld.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObservableStreaming_IncompleteResponse_DeliversTheAvailableItem(CancellationToken cancellationToken)
    {
        var source = new StreamSource(StreamingContentFormat.JsonLines);
        using var handler = new StubHttp { { Route.Get("/lines"), Reply.Stream(source) } };
        var api = RestService.ForGenerated<IStreamingApi>(BaseUrl, new RefitSettings { HttpMessageHandlerFactory = () => handler });
        var firstItem = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observer = new RecordingObserver<StreamItem> { OnNextStep = _ => firstItem.TrySetResult() };
        var observable = StreamingResponse.ToObservable(api.GetLines);

        using (observable.Subscribe(observer))
        {
            source.ReleaseText("{\"id\":1}\n");
            await firstItem.Task.WaitAsync(StreamTimeout, cancellationToken);
            await Assert.That(observer.Snapshot().Count).IsEqualTo(1);
            await Assert.That(observer.Terminated.Task.IsCompleted).IsFalse();
            await Assert.That(source.IsClosed).IsFalse();
        }

        await source.Closed.WaitAsync(StreamTimeout, cancellationToken);
        await Assert.That(observer.Terminated.Task.IsCompleted).IsFalse();
    }

    /// <summary>Verifies an observable delivers every item and completes when the sequence ends.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ObservableStreaming_FiniteSequence_Completes(CancellationToken cancellationToken)
    {
        var observer = new RecordingObserver<int>();

        using (StreamingResponse.ToObservable(static () => CountAsync(ExpectedId3)).Subscribe(observer))
        {
            await observer.Terminated.Task.WaitAsync(StreamTimeout, cancellationToken);
        }

        await Assert.That(observer.Snapshot()).IsEquivalentTo([1, ExpectedId2, ExpectedId3]);
        await Assert.That(observer.Completed).IsTrue();
        await Assert.That(observer.Error).IsNull();
    }

    /// <summary>Verifies streaming works through the reflection (non-inline) path for a dynamic route.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsViaReflectionPathForDynamicRoute()
    {
        var fixture = CreateFixture(JsonMediaType, "[{\"id\":4},{\"id\":5}]");

        var ids = new List<int>();
        await foreach (var item in fixture.GetGroupArray("g1"))
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([ExpectedId4, ExpectedId5]);
    }

    /// <summary>Verifies a newline-delimited JSON response is streamed line by line.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsJsonLinesElements()
    {
        var fixture = CreateFixture("application/x-ndjson", "{\"id\":1}\n{\"id\":2}\n\n{\"id\":3}\n");

        var ids = new List<int>();
        await foreach (var item in fixture.GetLines())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([1, ExpectedId2, ExpectedId3]);
    }

    /// <summary>Verifies the alternate JSON Lines media type is also streamed line by line.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsJsonLinesForAlternateMediaType()
    {
        var fixture = CreateFixture("application/jsonl", "{\"id\":10}\n{\"id\":20}\n");

        var ids = new List<int>();
        await foreach (var item in fixture.GetLines())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([ExpectedId10, ExpectedId20]);
    }

    /// <summary>Verifies a server-sent events response yields one item per <c>data</c> event.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsServerSentEvents()
    {
        var fixture = CreateFixture(EventStreamMediaType, TwoEventSse);

        var ids = new List<int>();
        await foreach (var item in fixture.GetEvents())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([1, ExpectedId2]);
    }

    /// <summary>Verifies server-sent events stream through the reflection (non-inline) path for a dynamic route.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsServerSentEventsViaReflectionPath()
    {
        var fixture = CreateFixture(EventStreamMediaType, TwoEventSse);

        var ids = new List<int>();
        await foreach (var item in fixture.GetGroupEvents("g1"))
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([1, ExpectedId2]);
    }

    /// <summary>Verifies the generated and reflection execution paths yield the same server-sent event sequence.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ServerSentEventsProduceSameSequenceAcrossExecutionPaths()
    {
        const string body = "data: {\"id\":1}\n\ndata: {\"id\":2}\n\ndata: {\"id\":3}\n\n";

        var generatedFixture = CreateFixture(EventStreamMediaType, body);
        var generated = new List<int>();
        await foreach (var item in generatedFixture.GetEvents())
        {
            generated.Add(item!.Id);
        }

        var reflectionFixture = CreateFixture(EventStreamMediaType, body);
        var reflection = new List<int>();
        await foreach (var item in reflectionFixture.GetGroupEvents("g1"))
        {
            reflection.Add(item!.Id);
        }

        await Assert.That(generated).IsEquivalentTo([1, ExpectedId2, ExpectedId3]);
        await Assert.That(reflection).IsEquivalentTo(generated);
    }

    /// <summary>Verifies the source-generated metadata path streams server-sent events.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsServerSentEventsWithSourceGenContext()
    {
        var fixture = CreateFixture(
            EventStreamMediaType,
            TwoEventSse,
            new SystemTextJsonContentSerializer(StreamingJsonContext.Default.Options));

        var ids = new List<int>();
        await foreach (var item in fixture.GetEvents())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([1, ExpectedId2]);
    }

    /// <summary>Verifies an HTTP error response throws when the stream is enumerated.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ErrorResponseThrowsOnEnumeration()
    {
        var handler = new StubHttp { { new RouteMatcher { Template = "*", Reusable = true }, Reply.Status(HttpStatusCode.InternalServerError) }, };
        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler };
        var fixture = RestService.For<IStreamingApi>(BaseUrl, settings);

        await Assert
            .That(async () =>
            {
                await foreach (var item in fixture.GetArray())
                {
                    _ = item;
                }
            })
            .Throws<ApiException>();
    }

    /// <summary>Verifies a serializer without streaming support throws a clear error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NonStreamingSerializerThrowsNotSupported()
    {
        var handler = new StubHttp { { new RouteMatcher { Template = "*", Reusable = true }, Reply.Content(new StringContent("[{\"id\":1}]", System.Text.Encoding.UTF8, JsonMediaType)) }, };

        var settings = new RefitSettings(new NonStreamingContentSerializer()) { HttpMessageHandlerFactory = () => handler, };
        var fixture = RestService.For<IStreamingApi>(BaseUrl, settings);

        await Assert
            .That(async () =>
            {
                await foreach (var item in fixture.GetArray())
                {
                    _ = item;
                }
            })
            .Throws<NotSupportedException>();
    }

    /// <summary>Verifies enumeration stops when the supplied cancellation token is cancelled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HonorsCancellationToken()
    {
        var fixture = CreateFixture(JsonMediaType, ThreeItemJson);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert
            .That(async () =>
            {
                await foreach (var item in fixture.GetArrayCancellable(cts.Token))
                {
                    _ = item;
                }
            })
            .Throws<OperationCanceledException>();
    }

    /// <summary>Verifies the source-generated metadata path streams a JSON array.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsJsonArrayWithSourceGenContext()
    {
        var fixture = CreateFixture(
            JsonMediaType,
            "[{\"id\":1},{\"id\":2}]",
            new SystemTextJsonContentSerializer(StreamingJsonContext.Default.Options));

        var ids = new List<int>();
        await foreach (var item in fixture.GetArray())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([1, ExpectedId2]);
    }

    /// <summary>Verifies the source-gen JSON Lines path handles CRLF endings, a line larger than the read buffer, and a final line with no trailing newline.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsJsonLinesWithSourceGenContextAndReaderEdges()
    {
        const int bufferExceedingGapLength = 5000;
        var bigGap = new string(' ', bufferExceedingGapLength);

        // Includes a whitespace-only line (skipped), a line larger than the read buffer, CRLF endings, and no final newline.
        var payload = $"{{\"id\":1}}\r\n   \r\n{{{bigGap}\"id\":2}}\r\n{{\"id\":3}}";
        var fixture = CreateFixture(
            "application/x-jsonlines",
            payload,
            new SystemTextJsonContentSerializer(StreamingJsonContext.Default.Options));

        var ids = new List<int>();
        await foreach (var item in fixture.GetLines())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([1, ExpectedId2, ExpectedId3]);
    }

    /// <summary>Verifies disposing a JSON array stream after one item cleans up the enumerator.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JsonArrayStreamDisposesEnumeratorEarly()
    {
        var fixture = CreateFixture(JsonMediaType, ThreeItemJson);

        await using var enumerator = fixture.GetArray().GetAsyncEnumerator();

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current!.Id).IsEqualTo(1);
    }

    /// <summary>Verifies disposing a JSON Lines stream after one item returns the pooled reader buffer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JsonLinesStreamDisposesEnumeratorEarly()
    {
        var fixture = CreateFixture(
            "application/x-ndjson",
            "{\"id\":1}\n{\"id\":2}\n{\"id\":3}\n",
            new SystemTextJsonContentSerializer(StreamingJsonContext.Default.Options));

        await using var enumerator = fixture.GetLines().GetAsyncEnumerator();

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current!.Id).IsEqualTo(1);
    }

    /// <summary>Verifies a response with no content type is treated as a JSON array.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsJsonArrayWhenResponseHasNoContentType()
    {
        var handler = new StubHttp { { new RouteMatcher { Template = "*", Reusable = true }, Reply.Content(new ByteArrayContent("[{\"id\":7}]"u8.ToArray())) }, };

        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler };
        var fixture = RestService.For<IStreamingApi>(BaseUrl, settings);

        var ids = new List<int>();
        await foreach (var item in fixture.GetArray())
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([ExpectedId7]);
    }

    /// <summary>Verifies the reflection path links the method cancellation token for a dynamic route.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamsViaReflectionPathWithCancellationToken()
    {
        var fixture = CreateFixture(JsonMediaType, "[{\"id\":8}]");

        var ids = new List<int>();
        await foreach (var item in fixture.GetGroupArrayCancellable("g1", CancellationToken.None))
        {
            ids.Add(item!.Id);
        }

        await Assert.That(ids).IsEquivalentTo([ExpectedId8]);
    }

    /// <summary>Yields the numbers from one up to a count, one at a time.</summary>
    /// <param name="count">The last number to yield.</param>
    /// <returns>The numbers in order.</returns>
    private static async IAsyncEnumerable<int> CountAsync(int count)
    {
        for (var value = 1; value <= count; value++)
        {
            await Task.Yield();
            yield return value;
        }
    }

    /// <summary>Creates a streaming fixture backed by a mock handler returning the given payload.</summary>
    /// <param name="mediaType">The response media type.</param>
    /// <param name="payload">The response body.</param>
    /// <param name="serializer">An optional content serializer; the default is used when null.</param>
    /// <returns>The streaming API fixture.</returns>
    private static IStreamingApi CreateFixture(string mediaType, string payload, IHttpContentSerializer? serializer = null)
    {
        var handler = new StubHttp { { new RouteMatcher { Template = "*", Reusable = true }, Reply.Content(new StringContent(payload, System.Text.Encoding.UTF8, mediaType)) }, };

        var settings = serializer is null ? new RefitSettings() : new RefitSettings(serializer);
        settings.HttpMessageHandlerFactory = () => handler;
        return RestService.For<IStreamingApi>(BaseUrl, settings);
    }
}
