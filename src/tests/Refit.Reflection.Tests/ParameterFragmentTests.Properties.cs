// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;

namespace Refit.Tests;

/// <summary>Checks that the route fragment factories produce disjoint kinds.</summary>
public sealed partial class ParameterFragmentTests
{
    /// <summary>Verifies the factories classify every valid argument and property index.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Factories_ValidIndexes_ProduceExclusiveKinds() =>
        Gen.Select(Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue], Gen.Bool, Gen.Char.Array[0, 12]).SampleAsync(static async (argument, property, optional, text) =>
        {
            var literal = ParameterFragment.Constant(new(text));
            var direct = ParameterFragment.Dynamic(argument, optional);
            var member = ParameterFragment.DynamicObject(argument, property, optional);

            await Assert.That((literal.IsConstant, literal.IsDynamicRoute, literal.IsObjectProperty)).IsEqualTo((true, false, false));
            await Assert.That((direct.IsConstant, direct.IsDynamicRoute, direct.IsObjectProperty)).IsEqualTo((false, true, false));
            await Assert.That((member.IsConstant, member.IsDynamicRoute, member.IsObjectProperty)).IsEqualTo((false, false, true));
            await Assert.That((direct.IsOptional, member.IsOptional)).IsEqualTo((optional, optional));
        });
}
