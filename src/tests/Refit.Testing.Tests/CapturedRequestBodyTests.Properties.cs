// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks capture availability depends on both completion and the byte limit.</summary>
public sealed class CapturedRequestBodyTests
{
    /// <summary>Verifies capture either returns the concatenated UTF-8 text or rejects an incomplete or truncated body.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task GetText_ChunkedBytes_MatchesCompletionAndLimitModel() =>
        Gen.Select(Gen.Byte.Array[0, 8].Array[0, 8], Gen.Int[-1, 32], Gen.Bool).SampleAsync(static async (chunks, limit, complete) =>
        {
            var capture = new CapturedRequestBody("text/plain", limit < 0 ? null : limit);
            foreach (var chunk in chunks)
            {
                capture.Append(chunk);
            }

            if (complete)
            {
                capture.Complete();
            }

            var bytes = chunks.SelectMany(static chunk => chunk).ToArray();
            if (complete && (limit < 0 || bytes.Length <= limit))
            {
                await Assert.That(capture.GetText()).IsEqualTo(Encoding.UTF8.GetString(bytes));
            }
            else
            {
                await Assert.That(capture.GetText).Throws<InvalidOperationException>();
            }

            if (limit < 0)
            {
                await Assert.That(() => RequestCapture.Bounded(limit)).Throws<ArgumentOutOfRangeException>();
            }
        });
}
