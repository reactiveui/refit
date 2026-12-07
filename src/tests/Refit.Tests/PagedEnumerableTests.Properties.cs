// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of the paged sequence against a list-of-lists model.</summary>
public partial class PagedEnumerableTests
{
    /// <summary>The most pages a generated listing holds.</summary>
    private const int MaxGeneratedPages = 6;

    /// <summary>The largest page limit a generated run asks for.</summary>
    private const int MaxGeneratedLimit = 8;

    /// <summary>A generated limit that lets two consecutive empty pages pass.</summary>
    private const int TwoEmptyPages = 2;

    /// <summary>Gets a generator of listings: pages of items, some of them empty.</summary>
    private static Gen<int[][]> ListingGen { get; } = Gen.Int[0, 99].Array[0, 4].Array[1, MaxGeneratedPages];

    /// <summary>Verifies every factory yields the concatenation of the page items, and the page limit and read-ahead only cut or reorder nothing.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Sequence_AnyFactoryListingLimitAndPrefetch_MatchesTheSelectManyModel() =>
        Gen.Select(ListingGen, Gen.Int[0, 2], Gen.Int[1, MaxGeneratedLimit], Gen.Bool, Gen.Bool).SampleAsync(
            static async (listing, factory, limit, limited, prefetch) =>
            {
                var sequence = Build(listing, factory);
                if (limited)
                {
                    sequence = sequence.WithMaxPages(limit);
                }

                if (prefetch)
                {
                    sequence = sequence.WithPrefetch();
                }

                var takenPages = limited ? listing.Take(limit).ToArray() : listing;
                List<int> items = [];
                await foreach (var item in sequence)
                {
                    items.Add(item);
                }

                List<int[]> pages = [];
                await foreach (var page in sequence.AsPages())
                {
                    pages.Add(page.Items);
                }

                using (Assert.Multiple())
                {
                    await Assert.That(items).IsEquivalentTo(takenPages.SelectMany(static page => page)).And.Count().IsEqualTo(takenPages.Sum(static page => page.Length));
                    await Assert.That(pages.Count).IsEqualTo(takenPages.Length);
                    await Assert.That(pages.SelectMany(static page => page).SequenceEqual(items)).IsTrue();
                }
            });

    /// <summary>Verifies a page limit that is not positive is rejected.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task WithMaxPages_AnyNonPositiveLimit_IsRejected() =>
        Gen.Select(ListingGen, Gen.Int[int.MinValue, 0]).SampleAsync(static async (listing, limit) =>
            await Assert.That(() => Build(listing, 0).WithMaxPages(limit)).Throws<ArgumentOutOfRangeException>());

    /// <summary>Compares consecutive empty-page limits with a listing model, with and without read-ahead.</summary>
    /// <param name="cancellationToken">The test token.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task WithMaxConsecutiveEmptyPages_Listing_MatchesTheExpectedPrefix(CancellationToken cancellationToken) =>
        Gen.Select(ListingGen, Gen.OneOf<int?>(null, 0, 1, TwoEmptyPages), Gen.Bool).SampleAsync(async (listing, limit, prefetch) =>
        {
            var sequence = Build(listing, 0).WithMaxConsecutiveEmptyPages(limit).WithMaxPages(listing.Length);
            if (prefetch)
            {
                sequence = sequence.WithPrefetch();
            }

            var emptyPages = 0;
            var stopAt = Array.FindIndex(listing, page =>
            {
                emptyPages = page.Length == 0 ? emptyPages + 1 : 0;
                return emptyPages > limit;
            });

            List<int> actual = [];
            Func<Task> collect = async () =>
            {
                await foreach (var item in sequence.WithCancellation(cancellationToken))
                {
                    actual.Add(item);
                }
            };

            if (stopAt < 0)
            {
                await Assert.That(collect).ThrowsNothing();
            }
            else
            {
                await Assert.That(collect).ThrowsExactly<InvalidOperationException>();
            }

            var expected = listing.Take(stopAt < 0 ? listing.Length : stopAt).SelectMany(static page => page);
            await Assert.That(actual.SequenceEqual(expected)).IsTrue();
            await Assert.That((await CollectAsync(sequence.AsPages())).Count).IsEqualTo(listing.Length);
        });

    /// <summary>Verifies the default budget stops item reads without changing page reads or explicit opt-outs.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task EmptyPages_DefaultBudget_StopsOnlyItemEnumeration()
    {
        const int defaultBudget = 64;
        int[][] listing = [.. Enumerable.Repeat(Array.Empty<int>(), defaultBudget + 1), [1]];
        var sequence = Build(listing, 0);

        await Assert.That(async () => await CollectAsync(sequence)).ThrowsExactly<InvalidOperationException>();
        await Assert.That(await CollectAsync(sequence.WithMaxConsecutiveEmptyPages(null))).IsEquivalentTo([1]);
        await Assert.That((await CollectAsync(sequence.AsPages())).Count).IsEqualTo(listing.Length);
        await Assert.That(() => sequence.WithMaxConsecutiveEmptyPages(-1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies a page that is an unsuccessful response surfaces as an exception after the earlier items, never as a shorter sequence.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task Sequence_UnsuccessfulResponseAtAnyPage_ThrowsAfterTheEarlierItems() =>
        Gen.Select(ListingGen, Gen.Int[0, MaxGeneratedPages - 1], Gen.Bool).SampleAsync(static async (listing, failAt, prefetch) =>
        {
            using HttpRequestMessage request = new(HttpMethod.Get, "https://api.example.com/items");
            var sequence = PagedEnumerable.FromOffset(
                (offset, _) => Task.FromResult(offset == failAt
                    ? new ApiResponse<int[]>(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError) { RequestMessage = request }, null, new())
                    : new ApiResponse<int[]>(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { RequestMessage = request }, listing[offset], new())),
                static page => page.Content,
                (_, offset) => offset + 1 < listing.Length ? offset + 1 : null);
            if (prefetch)
            {
                sequence = sequence.WithPrefetch();
            }

            List<int> items = [];
            var reachesFailure = failAt < listing.Length;

            Func<Task> enumerate = async () =>
            {
                await foreach (var item in sequence)
                {
                    items.Add(item);
                }
            };

            if (reachesFailure)
            {
                await Assert.That(enumerate).ThrowsException();
            }
            else
            {
                await Assert.That(enumerate).ThrowsNothing();
            }

            var expected = listing.Take(Math.Min(failAt, listing.Length)).SelectMany(static page => page);
            await Assert.That(items.SequenceEqual(expected)).IsTrue();
        });

    /// <summary>Builds a sequence over a listing through one of the factories.</summary>
    /// <param name="listing">The pages the server holds.</param>
    /// <param name="factory">Zero for <c>Create</c>, one for <c>FromOffset</c>, two for <c>FromCursor</c>.</param>
    /// <returns>The sequence.</returns>
    private static PagedEnumerable<ListingPage, int> Build(int[][] listing, int factory)
    {
        ListingPage Read(int index) => new(index, index < listing.Length ? listing[index] : []);
        static int[]? Items(ListingPage page) => page.Items.Length == 0 ? null : page.Items;
        bool HasNext(ListingPage page) => page.Index + 1 < listing.Length;

        return factory switch
        {
            0 => PagedEnumerable.Create(
                0,
                (index, _) => Task.FromResult(Read(index)),
                Items,
                (page, index) => HasNext(page) ? PageContinuation.To(index + 1) : default),
            1 => PagedEnumerable.FromOffset(
                (offset, _) => Task.FromResult(Read(offset)),
                Items,
                (page, offset) => HasNext(page) ? offset + 1 : null),
            _ => PagedEnumerable.FromCursor(
                (cursor, _) => Task.FromResult(Read(cursor is null ? 0 : int.Parse(cursor, System.Globalization.CultureInfo.InvariantCulture))),
                Items,
                page => CursorAfter(page, HasNext(page))),
        };
    }

    /// <summary>Gets the cursor after a page: the next position, or a null or empty cursor that both end the sequence.</summary>
    /// <param name="page">The page just read.</param>
    /// <param name="hasNext">Whether a page follows.</param>
    /// <returns>The cursor.</returns>
    private static string? CursorAfter(ListingPage page, bool hasNext)
    {
        if (hasNext)
        {
            return (page.Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return int.IsEvenInteger(page.Index) ? null : string.Empty;
    }

    /// <summary>A page of the generated listing.</summary>
    /// <param name="Index">The position of the page.</param>
    /// <param name="Items">The items on the page.</param>
    private sealed record ListingPage(int Index, int[] Items);
}
