// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Property-based checks of the paging helpers against random offsets, counts and totals.</summary>
public partial class GeneratedPagingTests
{
    /// <summary>The most items a generated page holds.</summary>
    private const int MaxGeneratedItems = 20;

    /// <summary>Gets a generator of offsets that includes values within a page of the largest int.</summary>
    private static Gen<int> OffsetGen { get; } = Gen.OneOf(Gen.Int, Gen.Int[int.MaxValue - MaxGeneratedItems, int.MaxValue]);

    /// <summary>Gets a generator of totals that are sometimes unknown.</summary>
    private static Gen<long?> TotalGen { get; } =
        Gen.Select(Gen.Bool, Gen.OneOf(Gen.Long, Gen.Long[0, 40]), static (known, total) => known ? total : (long?)null);

    /// <summary>Gets a generator of tokens that are sometimes absent.</summary>
    private static Gen<int?> OptionalTokenGen { get; } =
        Gen.Select(Gen.Bool, Gen.Int, static (present, token) => present ? token : (int?)null);

    /// <summary>Verifies a continuation, when one is returned, advances past the offset and stays below the total.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task NextOffset_AnyOffsetCountAndTotal_MatchesTheModelWithoutWrapping() =>
        Gen.Select(OffsetGen, Gen.Int[0, MaxGeneratedItems], Gen.Bool, TotalGen)
            .SampleAsync(static async (offset, count, asCollection, total) =>
            {
                var items = asCollection ? Enumerable.Repeat(0, count).ToList() : Enumerable.Repeat(0, count);

                var next = GeneratedPaging.NextOffset(offset, items, total);

                var wide = (long)offset + count;
                var expectedHasNext = total is { } known && count > 0 && wide < known && wide <= int.MaxValue;
                using (Assert.Multiple())
                {
                    await Assert.That(next.HasNext).IsEqualTo(expectedHasNext);
                    if (next.HasNext)
                    {
                        await Assert.That((long)next.Token).IsEqualTo(wide);
                        await Assert.That(next.Token).IsGreaterThan(offset);
                    }
                }
            });

    /// <summary>Verifies an offset that cannot grow without overflowing the int ends the sequence instead of wrapping.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task NextOffset_OffsetNearTheLargestInt_NeverWrapsBackwards() =>
        Gen.Select(Gen.Int[int.MaxValue - MaxGeneratedItems, int.MaxValue], Gen.Int[1, MaxGeneratedItems])
            .SampleAsync(static async (offset, count) =>
            {
                var next = GeneratedPaging.NextOffset(offset, new int[count], long.MaxValue);

                await Assert.That(!next.HasNext || next.Token > offset).IsTrue();
            });

    /// <summary>Verifies an absent or empty page, or an unknown total, never continues whatever the offset.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task NextOffset_NoItemsOrNoTotal_Ends() =>
        Gen.Select(OffsetGen, Gen.Int[1, MaxGeneratedItems], Gen.Long).SampleAsync(static async (offset, count, total) =>
        {
            using (Assert.Multiple())
            {
                await Assert.That(GeneratedPaging.NextOffset<int>(offset, null, total).HasNext).IsFalse();
                await Assert.That(GeneratedPaging.NextOffset(offset, Array.Empty<int>(), total).HasNext).IsFalse();
                await Assert.That(GeneratedPaging.NextOffset(offset, new int[count], null).HasNext).IsFalse();
            }
        });

    /// <summary>Verifies a nullable token continues exactly when it has a value, and carries that value.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public Task NextValue_NullableToken_ContinuesExactlyWhenItHasAValue() =>
        OptionalTokenGen.SampleAsync(static async token =>
        {
            var next = GeneratedPaging.NextValue(token);

            using (Assert.Multiple())
            {
                await Assert.That(next.HasNext).IsEqualTo(token.HasValue);
                await Assert.That(next.Token).IsEqualTo(token.GetValueOrDefault());
            }
        });

    /// <summary>Verifies any text is either read as a link that keeps its spelling or rejected with <see cref="InvalidOperationException"/>.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    [Test]
    public async Task ToLink_AnyText_ReturnsAUriOrThrowsInvalidOperation() =>
        await Assert.That(static () => Gen.String.Sample(static text =>
        {
            try
            {
                return GeneratedPaging.ToLink(text) is null == string.IsNullOrEmpty(text);
            }
            catch (InvalidOperationException)
            {
                return !string.IsNullOrEmpty(text);
            }
        })).ThrowsNothing();
}
