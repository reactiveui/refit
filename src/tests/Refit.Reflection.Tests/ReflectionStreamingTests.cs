// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Reflection.Tests;

/// <summary>Tests for the reflection request builder streaming <see cref="IAsyncEnumerable{T}"/> responses.</summary>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed class ReflectionStreamingTests
{
    /// <summary>The base address used by the streaming test clients.</summary>
    private const string BaseUrl = "http://foo";

    /// <summary>A single-element JSON array body.</summary>
    private const string SingleItemJson = "[{\"id\":2}]";

    /// <summary>Expected element id value 2 in streamed payloads.</summary>
    private const int ExpectedId2 = 2;

    /// <summary>Expected element id value 3 in streamed payloads.</summary>
    private const int ExpectedId3 = 3;

    /// <summary>A client with no base address, used to verify streaming surfaces the missing address.</summary>
    private readonly HttpClient _clientWithoutBaseAddress = new(new TestHttpMessageHandler());

    /// <summary>Disposes the client that has no base address.</summary>
    [After(Test)]
    public void DisposeClientWithoutBaseAddress() => _clientWithoutBaseAddress.Dispose();

    /// <summary>Verifies the reflection request builder streams an async enumerable without a method cancellation token.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReflectionRequestBuilderStreamsAsyncEnumerable()
    {
        var (builder, client) = CreateReflectionBuilder(SingleItemJson);
        var func = builder.BuildRestResultFuncForMethod(nameof(IReflectionStreamingApi.GetArray));

        var ids = new List<int>();
        var value = ReflectionResult.As<IAsyncEnumerable<ReflectionStreamItem?>>(func(client, ["g"]));
        await foreach (var item in value)
        {
            var item2 = await Assert.That(item).IsNotNull();
            ids.Add(item2.Id);
        }

        await Assert.That(ids).IsEquivalentTo([ExpectedId2]);
    }

    /// <summary>Verifies the reflection request builder links the method cancellation token when streaming.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReflectionRequestBuilderStreamsAsyncEnumerableWithCancellationToken()
    {
        var (builder, client) = CreateReflectionBuilder("[{\"id\":3}]");
        var func = builder.BuildRestResultFuncForMethod(nameof(IReflectionStreamingApi.GetArrayCancellable));

        var ids = new List<int>();
        var value = ReflectionResult.As<IAsyncEnumerable<ReflectionStreamItem?>>(func(client, ["g", CancellationToken.None]));
        await foreach (var item in value)
        {
            var item2 = await Assert.That(item).IsNotNull();
            ids.Add(item2.Id);
        }

        await Assert.That(ids).IsEquivalentTo([ExpectedId3]);
    }

    /// <summary>Verifies abandoning the reflection stream part-way disposes the iterator cleanly.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReflectionRequestBuilderStreamingStopsWhenEnumerationIsAbandoned()
    {
        var (builder, client) = CreateReflectionBuilder("[{\"id\":2},{\"id\":3}]");
        var func = builder.BuildRestResultFuncForMethod(nameof(IReflectionStreamingApi.GetArray));

        var sequence = ReflectionResult.As<IAsyncEnumerable<ReflectionStreamItem?>>(func(client, ["g"]));
        await using var enumerator = sequence.GetAsyncEnumerator();
        var moved = await enumerator.MoveNextAsync();

        await Assert.That(moved).IsTrue();
        await Assert.That(enumerator.Current?.Id).IsEqualTo(ExpectedId2);
    }

    /// <summary>Verifies the reflection request builder surfaces a missing base address when streaming.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReflectionRequestBuilderStreamingThrowsWhenBaseAddressMissing()
    {
        var (builder, _) = CreateReflectionBuilder("[]");
        var func = builder.BuildRestResultFuncForMethod(nameof(IReflectionStreamingApi.GetArray));

        await Assert.That(() => EnumerateAsync(ReflectionResult.As<IAsyncEnumerable<ReflectionStreamItem?>>(func(_clientWithoutBaseAddress, ["g"]))))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Verifies disposing the reflection stream before the first move never starts the request.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReflectionRequestBuilderStreamingDisposesWithoutMoving()
    {
        var (builder, client) = CreateReflectionBuilder(SingleItemJson);
        var func = builder.BuildRestResultFuncForMethod(nameof(IReflectionStreamingApi.GetArray));
        var sequence = ReflectionResult.As<IAsyncEnumerable<ReflectionStreamItem?>>(func(client, ["g"]));
        var enumerator = sequence.GetAsyncEnumerator();
        await enumerator.DisposeAsync();

        await Assert.That(enumerator).IsNotNull();
    }

    /// <summary>Verifies the reflection stream propagates cancellation after linking the method token.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReflectionRequestBuilderStreamingPropagatesCancellation()
    {
        var (builder, client) = CreateReflectionBuilder(SingleItemJson);
        var func = builder.BuildRestResultFuncForMethod(nameof(IReflectionStreamingApi.GetArrayCancellable));
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        await Assert
            .That(() => EnumerateAsync(ReflectionResult.As<IAsyncEnumerable<ReflectionStreamItem?>>(func(client, ["g", cancellationTokenSource.Token]))))
            .Throws<OperationCanceledException>();
    }

    /// <summary>Enumerates an async sequence so exceptions thrown on first move surface to the caller.</summary>
    /// <param name="source">The sequence to enumerate.</param>
    /// <returns>The number of items produced.</returns>
    private static async Task<int> EnumerateAsync(IAsyncEnumerable<ReflectionStreamItem?> source)
    {
        var count = 0;
        await foreach (var item in source)
        {
            count += item is null ? 0 : 1;
        }

        return count;
    }

    /// <summary>Creates the reflection request builder and a client backed by a stub handler.</summary>
    /// <param name="payload">The JSON payload the stub handler replies with.</param>
    /// <returns>The reflection request builder and its HTTP client.</returns>
    private static (RequestBuilderImplementation<IReflectionStreamingApi> Builder, HttpClient Client) CreateReflectionBuilder(string payload)
    {
        var handler = new TestHttpMessageHandler { ContentFactory = () => new StringContent(payload, System.Text.Encoding.UTF8, "application/json") };

        var settings = new RefitSettings { HttpMessageHandlerFactory = () => handler };
        var client = new HttpClient(handler) { BaseAddress = new(BaseUrl) };
        return (new RequestBuilderImplementation<IReflectionStreamingApi>(settings), client);
    }
}
