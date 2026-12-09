// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using BenchmarkDotNet.Attributes;

namespace Refit.Benchmarks;

/// <summary>Compares Refit IAsyncEnumerable streaming against buffering the whole response into a list.</summary>
[System.Diagnostics.DebuggerDisplay("{Count}")]
[MemoryDiagnoser]
public class StreamingBenchmark
{
    /// <summary>The host address used for requests.</summary>
    private const string Host = "https://github.com";

    /// <summary>The small payload item count.</summary>
    private const int SmallItemCount = 10;

    /// <summary>The large payload item count.</summary>
    private const int LargeItemCount = 1000;

    /// <summary>The Refit streaming service under test.</summary>
    private IStreamingService? _service;

    /// <summary>Gets or sets the number of items in the response payload.</summary>
    [Params(SmallItemCount, LargeItemCount)]
    public int Count { get; set; }

    /// <summary>Builds the payload and Refit service before the benchmarks run.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var options = SystemTextJsonContentSerializer.GetDefaultJsonSerializerOptions();

        var users = new List<User>(Count);
        for (var i = 0; i < Count; i++)
        {
            users.Add(new() { Id = i, Name = "name", Bio = "bio", Url = "url", Followers = i, Following = i });
        }

        var payload = JsonSerializer.Serialize(users, options);

        _service = RestService.For<IStreamingService>(
            Host,
            new(new SystemTextJsonContentSerializer(options)) { HttpMessageHandlerFactory = () => new StaticValueHttpResponseHandler(payload, HttpStatusCode.OK), });
    }

    /// <summary>Streams and counts the response through Refit's IAsyncEnumerable support.</summary>
    /// <returns>The number of items read.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> RefitStreamingAsync()
    {
        var count = 0;
        await foreach (var user in GlobalSetupState.Require(_service).StreamItemsAsync().ConfigureAwait(false))
        {
            if (user is not null)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Buffers the whole response into a list through Refit.</summary>
    /// <returns>The number of items read.</returns>
    [Benchmark]
    public async Task<int> RefitBufferedAsync()
    {
        var users = await GlobalSetupState.Require(_service).GetItemsAsync().ConfigureAwait(false);
        return users.Count;
    }

    /// <summary>Reads bounded text through Refit.</summary>
    /// <returns>The decoded response.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<string> RefitBoundedTextAsync() => GlobalSetupState.Require(_service).GetItemsTextAsync();

    /// <summary>Counts streamed items as an observable subscriber.</summary>
    /// <returns>The number of items received.</returns>
    [Benchmark]
    public async Task<int> RefitObservableAsync()
    {
        var observer = new CountingObserver();
        var observable = StreamingResponse.ToObservable(GlobalSetupState.Require(_service).StreamItemsAsync);
        using var subscription = observable.Subscribe(observer);
        return await observer.Count.ConfigureAwait(false);
    }

    /// <summary>Consumes streamed users without storing them.</summary>
    private sealed class CountingObserver : IObserver<User>
    {
        /// <summary>The result published on completion.</summary>
        private readonly TaskCompletionSource<int> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The number of users received.</summary>
        private int _count;

        /// <summary>Gets the final count.</summary>
        public Task<int> Count => _result.Task;

        /// <inheritdoc/>
        public void OnNext(User value)
        {
            if (value is not null)
            {
                _count++;
            }
        }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => _result.SetException(error);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => _result.SetResult(_count);
    }
}
