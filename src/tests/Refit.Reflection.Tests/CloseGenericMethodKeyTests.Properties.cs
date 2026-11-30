// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks the structural key contract across varying generic type vectors.</summary>
public sealed partial class CloseGenericMethodKeyTests
{
    /// <summary>Verifies independently allocated type vectors compare by contents, not identity.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Equals_ClonedAndAlteredTypeVectors_FollowsStructuralEquality() =>
        Gen.OneOf(typeof(string), typeof(int), typeof(decimal), typeof(DateTime)).Array[1, 6].SampleAsync(static async types =>
        {
            var method = typeof(IGenericMethodKeyFixture).GetMethod(nameof(IGenericMethodKeyFixture.GenericMethod))!;
            var key = new CloseGenericMethodKey(method, types);
            var copy = new CloseGenericMethodKey(method, [.. types]);
            Type[] changed = [.. types];
            changed[^1] = typeof(Guid);

            await Assert.That(key.Equals(key) && key.Equals(copy) && copy.Equals(key)).IsTrue();
            await Assert.That(key.GetHashCode()).IsEqualTo(copy.GetHashCode());
            await Assert.That(key.Equals(new(method, changed))).IsFalse();
            await Assert.That(key.Equals(new(method, types[..^1]))).IsFalse();
        });
}
