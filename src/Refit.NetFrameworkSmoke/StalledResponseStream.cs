// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace Refit.NetFrameworkSmoke;

/// <summary>A response body that never delivers a byte until it is disposed, like a server that stops sending.</summary>
internal sealed class StalledResponseStream : Stream
{
    /// <summary>Completes the pending read once the stream is disposed.</summary>
    private readonly TaskCompletionSource<int> _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Gets a value indicating whether the stream has been disposed.</summary>
    internal bool IsDisposed => _disposed.Task.IsCompleted;

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => _disposed.Task;

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    /// <remarks>.NET Framework 4.7.2 and later copy response content through this method, so it waits like <see cref="ReadAsync(byte[], int, int, CancellationToken)"/>.</remarks>
    public override IAsyncResult BeginRead(byte[] buffer, int offset, int count, AsyncCallback? callback, object? state)
    {
        var read = new TaskCompletionSource<int>(state, TaskCreationOptions.RunContinuationsAsynchronously);
        _ = _disposed.Task.ContinueWith(
            static (_, pending) =>
            {
                var (result, completed) = ((TaskCompletionSource<int>, AsyncCallback?))pending!;
                result.SetException(new ObjectDisposedException(nameof(StalledResponseStream)));
                completed?.Invoke(result.Task);
            },
            (read, callback),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
        return read.Task;
    }

    /// <inheritdoc/>
    /// <remarks>A read only ends when the stream is disposed, so it always reports the disposal.</remarks>
    public override int EndRead(IAsyncResult asyncResult) => throw new ObjectDisposedException(nameof(StalledResponseStream));

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _ = _disposed.TrySetException(new ObjectDisposedException(nameof(StalledResponseStream)));
        base.Dispose(disposing);
    }
}
