// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks equality and hash consistency of reflection dispatch cache keys.</summary>
public sealed class MethodTableKeyTests
{
    /// <summary>Gets vectors of parameter or generic argument types.</summary>
    private static Gen<Type[]> TypeVectors { get; } = Gen.OneOf(typeof(string), typeof(int), typeof(decimal)).Array[1, 6];

    /// <summary>Verifies equality depends on the name and each ordered type vector.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Equals_ClonedAndAlteredKeys_FollowsStructuralEquality() =>
        Gen.Select(TypeVectors, TypeVectors).SampleAsync(static async (parameters, generics) =>
        {
            var key = new MethodTableKey("Get", parameters, generics);
            var copy = new MethodTableKey("Get", [.. parameters], [.. generics]);
            var changedArguments = new MethodTableKey("Get", parameters, [.. generics[..^1], typeof(Guid)]);
            var changedParameters = new MethodTableKey("Get", [.. parameters[..^1], typeof(Guid)], generics);

            await Assert.That(key.Equals(key) && key.Equals(copy) && copy.Equals(key)).IsTrue();
            await Assert.That(key.GetHashCode()).IsEqualTo(copy.GetHashCode());
            await Assert.That(key.Equals(changedArguments) || key.Equals(changedParameters)).IsFalse();
            await Assert.That(key.Equals(new("get", parameters, generics))).IsFalse();
            await Assert.That(key.Equals(new("Get", parameters[..^1], generics))).IsFalse();
            await Assert.That(key.Equals(new("Get", parameters, generics[..^1]))).IsFalse();
        });
}
