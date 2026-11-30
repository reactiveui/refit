// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using Refit.Testing;

namespace Refit.Tests;

/// <content>Properties for synchronous Refit members reached through a default implementation.</content>
public partial class ExplicitInterfaceRefitTests
{
    /// <summary>Checks that a nonpublic synchronous request supplies its response to the default implementation.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public Task DefaultInterfaceImplementation_InternalRefitMethod_ReturnsTheResponseValue() =>
        Gen.Int[int.MinValue, int.MaxValue - 1].SampleAsync(
            static async value =>
            {
                using var handler = new StubHttp { { Route.Get(BarUrl), Reply.Json(value.ToString(System.Globalization.CultureInfo.InvariantCulture)) }, };
                var client = handler.CreateClient<IInternalFoo>(BaseUrl);
                await Assert.That(((IFoo)client).Bar()).IsEqualTo(value + 1);
                await handler.VerifyAllCalledAsync();
            },
            iter: 48,
            threads: 1);
}
