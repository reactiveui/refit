// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using CsCheck;

namespace Refit.Testing.Tests;

/// <summary>Checks forwarding during partial and full body capture.</summary>
public sealed partial class CapturingContentTests
{
    /// <summary>Verifies a capture limit never truncates the actual bytes the reader sees.</summary>
    /// <param name="cancellationToken">The test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task ReadAsStreamAsync_ChunkedReads_PassThroughUnderAnyLimit(CancellationToken cancellationToken) =>
        Gen.Select(Gen.Byte.Array[0, 80], Gen.Int[0, 80], Gen.Int[1, 16]).SampleAsync(async (body, limit, chunk) =>
        {
            var capture = new CapturedRequestBody(null, limit);
            using var content = new CapturingContent(new ByteArrayContent(body), capture);
            await using var stream = await content.ReadAsStreamAsync(cancellationToken);
            var buffer = new byte[chunk];
            await using var observed = new MemoryStream();
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken)) != 0)
            {
                observed.Write(buffer.AsSpan(0, read));
            }

            await Assert.That(observed.ToArray().SequenceEqual(body)).IsTrue();
            if (body.Length <= limit)
            {
                await Assert.That(capture.GetText()).IsEqualTo(Encoding.UTF8.GetString(body));
            }
            else
            {
                await Assert.That(capture.GetText).Throws<InvalidOperationException>();
            }
        });
}
