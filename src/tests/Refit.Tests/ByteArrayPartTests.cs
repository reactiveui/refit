// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.Tests;

/// <summary>Tests for <see cref="ByteArrayPart"/>.</summary>
public sealed class ByteArrayPartTests
{
    /// <summary>The file name used by the fixtures.</summary>
    private const string FileName = "data.bin";

    /// <summary>Verifies the part keeps the bytes it was given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PartExposesItsBytes()
    {
        byte[] bytes = [1, 2];

        await Assert.That(new ByteArrayPart(bytes, FileName).Value).IsSameReferenceAs(bytes);
    }

    /// <summary>Verifies a missing byte array is rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingBytesAreRejected() =>
        await Assert.That(static () => new ByteArrayPart(NullArgument.Of<byte[]>(), FileName)).ThrowsExactly<ArgumentNullException>();
}
