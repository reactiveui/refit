// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Verifies the page pump against a model of a scripted server, with and without read-ahead.</summary>
public class PagePumpTests
{
    /// <summary>The most steps a generated script holds.</summary>
    private const int MaxScriptLength = 8;

    /// <summary>The most pages a generated run may fetch.</summary>
    private const int MaxPagesLimit = 6;

    /// <summary>The most good pages before a failing response.</summary>
    private const int MaxGoodPages = 4;

    /// <summary>The lowest HTTP status code that reports an error.</summary>
    private const int LowestErrorStatus = 400;

    /// <summary>The highest HTTP status code that reports an error.</summary>
    private const int HighestErrorStatus = 599;

    /// <summary>The way the consumer leaves the enumeration.</summary>
    private enum Stop
    {
        /// <summary>The consumer reads every page.</summary>
        None = 0,

        /// <summary>The consumer breaks out of the loop after a number of pages.</summary>
        Break = 1,

        /// <summary>The consumer cancels the token after a number of pages.</summary>
        Cancel = 2,
    }

    /// <summary>The kind of reply the scripted server gives for a token.</summary>
    private enum Kind
    {
        /// <summary>A page.</summary>
        Page = 0,

        /// <summary>A <see langword="null"/> page, which ends the sequence.</summary>
        Null = 1,

        /// <summary>A fetch that throws.</summary>
        FetchFails = 2,

        /// <summary>A page whose continuation selector throws.</summary>
        ContinuationFails = 3,
    }

    /// <summary>Gets a generator of server replies, weighted towards pages.</summary>
    private static Gen<Step> StepGen { get; } = Gen.Select(
        Gen.OneOf(Kind.Page, Kind.Page, Kind.Page, Kind.Page, Kind.Null, Kind.FetchFails, Kind.ContinuationFails),
        Gen.OneOf(true, true, true, false),
        static (kind, hasNext) => new Step(kind, hasNext));

    /// <summary>Gets a generator of server scripts: pages, null pages, failing fetches and failing continuations.</summary>
    private static Gen<Step[]> ScriptGen { get; } = StepGen.Array[1, MaxScriptLength];

    /// <summary>Gets a generator of how the consumer ends the enumeration.</summary>
    private static Gen<StopPlan> StopGen { get; } =
        Gen.Select(Gen.OneOf(Stop.None, Stop.Break, Stop.Cancel), Gen.Int[1, MaxPagesLimit], static (mode, after) => new StopPlan(mode, after));

    /// <summary>Verifies the pages and the error match the model, and read-ahead changes neither.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task RunAsync_ScriptedServer_YieldsTheModelPrefixWithAndWithoutReadAhead() =>
        Gen.Select(ScriptGen, Gen.Int[1, MaxPagesLimit]).SampleAsync(static async (script, maxPages) =>
        {
            StopPlan readAll = new(Stop.None, 0);
            var expected = Model(script, maxPages, readAll);

            var plain = await RunAsync(script, false, maxPages, readAll);
            var ahead = await RunAsync(script, true, maxPages, readAll);

            using (Assert.Multiple())
            {
                await Assert.That(plain.Pages).IsEquivalentTo(expected.Pages);
                await Assert.That(plain.Pages.Count).IsEqualTo(expected.Pages.Count);
                await Assert.That(plain.Error).IsEqualTo(expected.Error);
                await Assert.That(ahead.Pages).IsEquivalentTo(plain.Pages);
                await Assert.That(ahead.Error).IsEqualTo(plain.Error);
                await Assert.That(plain.Calls).IsEqualTo(expected.Calls);
                await Assert.That(plain.Calls).IsLessThanOrEqualTo(maxPages);
                await Assert.That(ahead.Calls).IsEqualTo(plain.Calls);
            }
        });

    /// <summary>Verifies every page the server handed out is disposed exactly once, however the consumer leaves, and read-ahead costs at most one fetch.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task RunAsync_ConsumerStopsOrCancels_DisposesEveryPageOnceAndReadsAheadAtMostOne() =>
        Gen.Select(ScriptGen, Gen.Int[1, MaxPagesLimit], StopGen, Gen.Bool).SampleAsync(static async (script, maxPages, stop, prefetch) =>
        {
            var expected = Model(script, maxPages, stop);

            var run = await RunAsync(script, prefetch, maxPages, stop);

            var extraFetch = prefetch ? 1 : 0;
            using (Assert.Multiple())
            {
                await Assert.That(run.Pages).IsEquivalentTo(expected.Pages);
                await Assert.That(run.Error).IsEqualTo(expected.Error);
                await Assert.That(run.Created.TrueForAll(static created => created.DisposeCount == 1)).IsTrue();
                await Assert.That(run.Calls).IsLessThanOrEqualTo(maxPages);
                await Assert.That(run.Calls).IsGreaterThanOrEqualTo(expected.Calls);
                await Assert.That(run.Calls).IsLessThanOrEqualTo(expected.Calls + extraFetch);
            }
        });

    /// <summary>Verifies a page that is an unsuccessful response throws instead of ending the sequence quietly, and is disposed.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task RunAsync_UnsuccessfulResponsePage_ThrowsAndIsDisposed() =>
        Gen.Select(Gen.Int[0, MaxGoodPages], Gen.Bool, Gen.Int[LowestErrorStatus, HighestErrorStatus]).SampleAsync(static async (goodPages, prefetch, status) =>
        {
            using HttpRequestMessage request = new(HttpMethod.Get, "https://api.example.com/items");
            DisposalTrackingResponse? failing = null;
            var yielded = 0;

            Task<ApiResponse<int>> Fetch(int index, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (index < goodPages)
                {
                    return Task.FromResult(new ApiResponse<int>(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { RequestMessage = request }, index, new()));
                }

                failing = new((System.Net.HttpStatusCode)status) { RequestMessage = request };
                return Task.FromResult(new ApiResponse<int>(failing, 0, new()));
            }

            await Assert.That(async () =>
            {
                await foreach (var page in PagePump.RunAsync(0, Fetch, static (_, index) => PageContinuation.To(index + 1), prefetch, int.MaxValue, CancellationToken.None))
                {
                    yielded++;
                    page.Dispose();
                }
            }).ThrowsException();

            using (Assert.Multiple())
            {
                await Assert.That(yielded).IsEqualTo(goodPages);
                await Assert.That(failing is { IsDisposed: true }).IsTrue();
            }
        });

    /// <summary>Verifies the read-ahead test is the limit, an intact continuation and a following page, for random inputs.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task CanAdvance_AnyInputs_RequiresTheLimitAnIntactContinuationAndAFollowingPage() =>
        Gen.Select(Gen.Int[0, MaxPagesLimit], Gen.Int[0, MaxPagesLimit], Gen.Bool, Gen.Bool).SampleAsync(static async (fetched, maxPages, failed, hasNext) =>
        {
            var page = FetchedPage<string, int>.Of(
                "page",
                hasNext ? PageContinuation.To(1) : default,
                failed ? new InvalidOperationException("continuation") : null);

            using (Assert.Multiple())
            {
                await Assert.That(page.CanAdvance(fetched, maxPages)).IsEqualTo(fetched < maxPages && !failed && hasNext);
                await Assert.That(FetchedPage<string, int>.End.CanAdvance(fetched, maxPages)).IsFalse();
            }
        });

    /// <summary>Computes what the pump should yield for a script, without running it.</summary>
    /// <param name="script">The server script.</param>
    /// <param name="maxPages">The page limit.</param>
    /// <param name="stop">How the consumer leaves.</param>
    /// <returns>The expected outcome.</returns>
    private static Outcome Model(Step[] script, int maxPages, StopPlan stop)
    {
        List<int> pages = [];
        string? error = null;
        var calls = 0;
        var index = 0;
        var running = true;
        while (running)
        {
            calls++;
            var kind = KindAt(script, index);
            error = kind switch
            {
                Kind.FetchFails => FetchMessage(index),
                Kind.ContinuationFails when calls < maxPages && !StopsAfter(stop, pages.Count + 1) => ContinuationMessage(index),
                _ => null,
            };
            if (kind is Kind.Null or Kind.FetchFails)
            {
                break;
            }

            pages.Add(index);
            if (StopsAfter(stop, pages.Count))
            {
                error = stop.Mode == Stop.Cancel ? nameof(OperationCanceledException) : null;
                break;
            }

            running = error is null && calls < maxPages && script[index].HasNext;
            index++;
        }

        return new(pages, error, calls, []);
    }

    /// <summary>Gets the kind of reply for a token, with the end of the script reading as a null page.</summary>
    /// <param name="script">The server script.</param>
    /// <param name="index">The token.</param>
    /// <returns>The kind of reply.</returns>
    private static Kind KindAt(Step[] script, int index) => index < script.Length ? script[index].Kind : Kind.Null;

    /// <summary>Gets a value indicating whether the consumer leaves once it has read the given number of pages.</summary>
    /// <param name="stop">How the consumer leaves.</param>
    /// <param name="pageCount">The number of pages read.</param>
    /// <returns><see langword="true"/> when the consumer leaves.</returns>
    private static bool StopsAfter(StopPlan stop, int pageCount) => stop.Mode != Stop.None && pageCount == stop.After;

    /// <summary>Runs the pump against a script and records what it did.</summary>
    /// <param name="script">The server script.</param>
    /// <param name="prefetch">Whether read-ahead is on.</param>
    /// <param name="maxPages">The page limit.</param>
    /// <param name="stop">How the consumer leaves.</param>
    /// <returns>The observed outcome.</returns>
    private static async Task<Outcome> RunAsync(Step[] script, bool prefetch, int maxPages, StopPlan stop)
    {
        ScriptedServer server = new(script);
        using CancellationTokenSource cts = new();
        List<int> pages = [];
        string? error = null;
        try
        {
            await foreach (var page in PagePump.RunAsync(0, (index, _) => server.FetchAsync(index), (_, index) => server.Next(index), prefetch, maxPages, cts.Token))
            {
                pages.Add(page.Index);
                if (await LeaveAsync(stop, pages.Count, cts))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            error = nameof(OperationCanceledException);
        }
        catch (InvalidOperationException ex)
        {
            error = ex.Message;
        }

        return new(pages, error, server.Calls, server.Created);
    }

    /// <summary>Cancels the token when the consumer leaves by cancelling, and says whether it leaves by breaking.</summary>
    /// <param name="stop">How the consumer leaves.</param>
    /// <param name="pageCount">The number of pages read.</param>
    /// <param name="source">The source whose token the pump reads.</param>
    /// <returns><see langword="true"/> when the consumer breaks out of the loop.</returns>
    private static async Task<bool> LeaveAsync(StopPlan stop, int pageCount, CancellationTokenSource source)
    {
        var leaves = StopsAfter(stop, pageCount);
        if (leaves && stop.Mode == Stop.Cancel)
        {
            await source.CancelAsync();
        }

        return leaves && stop.Mode == Stop.Break;
    }

    /// <summary>Gets the message of the exception a failing fetch throws.</summary>
    /// <param name="index">The token that failed.</param>
    /// <returns>The message.</returns>
    private static string FetchMessage(int index) => $"fetch {index}";

    /// <summary>Gets the message of the exception a failing continuation selector throws.</summary>
    /// <param name="index">The token whose continuation failed.</param>
    /// <returns>The message.</returns>
    private static string ContinuationMessage(int index) => $"continuation {index}";

    /// <summary>One reply of the scripted server.</summary>
    /// <param name="Kind">What the server answers.</param>
    /// <param name="HasNext">Whether the page names a following page.</param>
    private readonly record struct Step(Kind Kind, bool HasNext);

    /// <summary>How and when the consumer leaves the enumeration.</summary>
    /// <param name="Mode">The way the consumer leaves.</param>
    /// <param name="After">The number of pages read before leaving.</param>
    private readonly record struct StopPlan(Stop Mode, int After);

    /// <summary>A page that counts how often it is disposed.</summary>
    /// <param name="index">The token that fetched the page.</param>
    private sealed class TrackedPage(int index) : IDisposable
    {
        /// <summary>Gets the token that fetched the page.</summary>
        public int Index { get; } = index;

        /// <summary>Gets the number of times the page was disposed.</summary>
        public int DisposeCount { get; private set; }

        /// <inheritdoc/>
        public void Dispose() => DisposeCount++;
    }

    /// <summary>A server that replies from a script and counts what it did.</summary>
    /// <param name="script">The server script.</param>
    private sealed class ScriptedServer(Step[] script)
    {
        /// <summary>Gets the pages the server handed out.</summary>
        public List<TrackedPage> Created { get; } = [];

        /// <summary>Gets the number of fetch calls made.</summary>
        public int Calls { get; private set; }

        /// <summary>Answers a fetch, throwing or faulting for a failing step.</summary>
        /// <param name="index">The token.</param>
        /// <returns>The page, or <see langword="null"/> at the end of the script.</returns>
        public Task<TrackedPage> FetchAsync(int index)
        {
            Calls++;
            switch (KindAt(script, index))
            {
                case Kind.Null:
                    {
                        return Task.FromResult(NullArgument.Of<TrackedPage>());
                    }

                case Kind.FetchFails:
                    {
                        InvalidOperationException error = new(FetchMessage(index));
                        return int.IsEvenInteger(index) ? throw error : Task.FromException<TrackedPage>(error);
                    }

                default:
                    {
                        TrackedPage page = new(index);
                        Created.Add(page);
                        return Task.FromResult(page);
                    }
            }
        }

        /// <summary>Computes the continuation for a page, throwing for a failing step.</summary>
        /// <param name="index">The token that fetched the page.</param>
        /// <returns>The continuation.</returns>
        /// <exception cref="InvalidOperationException">The step is scripted to fail.</exception>
        public PageContinuation<int> Next(int index)
        {
            if (script[index].Kind == Kind.ContinuationFails)
            {
                throw new InvalidOperationException(ContinuationMessage(index));
            }

            return script[index].HasNext ? PageContinuation.To(index + 1) : default;
        }
    }

    /// <summary>What a run yielded, how it ended and what it cost.</summary>
    /// <param name="Pages">The indexes of the yielded pages.</param>
    /// <param name="Error">The error that ended the run, or <see langword="null"/>.</param>
    /// <param name="Calls">The number of fetch calls made.</param>
    /// <param name="Created">The pages the server handed out.</param>
    private sealed record Outcome(List<int> Pages, string? Error, int Calls, List<TrackedPage> Created);
}
