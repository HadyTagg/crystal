// SPDX-License-Identifier: GPL-3.0-only
namespace Server.MirNetwork;

/// <summary>Single ordered transport writer; socket callbacks never touch game state.</summary>
internal sealed class OrderedSendPump
{
    private sealed class Batch
    {
        internal readonly byte[] Buffer;
        internal readonly int Length;
        internal int Offset;
        internal Batch(byte[] buffer, int length) { Buffer = buffer; Length = length; }
    }

    private readonly object _gate = new();
    private readonly Queue<Batch> _queue = new();
    private readonly Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask<int>> _send;
    private readonly int _maxBytes;
    private readonly CancellationTokenSource _stop = new();
    private bool _running, _sealed, _aborted;
    private int _pendingBytes, _residentBytes, _highWaterBytes;
    private Exception _failure;

    internal OrderedSendPump(Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask<int>> send, int maxBytes)
    {
        _send = send ?? throw new ArgumentNullException(nameof(send));
        if (maxBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        _maxBytes = maxBytes;
    }

    internal Exception Failure { get { lock (_gate) return _failure; } }
    internal int PendingBytes { get { lock (_gate) return _pendingBytes; } }
    internal int HighWaterBytes { get { lock (_gate) return _highWaterBytes; } }
    internal bool IsDrained { get { lock (_gate) return !_running && _queue.Count == 0; } }

    // Transfers exclusive ownership of this freshly serialized batch. Only one
    // send operation is in flight, and no waiting occurs on the game thread.
    internal bool TryEnqueue(byte[] buffer, int length)
    {
        if (buffer == null || length <= 0 || length > buffer.Length)
            throw new ArgumentOutOfRangeException(nameof(length));
        bool launch = false, overflow = false;
        lock (_gate)
        {
            if (_sealed || _aborted || _failure != null) return false;
            // Cap retained array capacity too, not just the wire length.
            if (buffer.Length > _maxBytes - _residentBytes)
            {
                FailLocked(new IOException($"Outbound backlog exceeded {_maxBytes} bytes."));
                overflow = true;
            }
            else
            {
                _queue.Enqueue(new Batch(buffer, length));
                _residentBytes += buffer.Length;
                _pendingBytes += length;
                _highWaterBytes = Math.Max(_highWaterBytes, _pendingBytes);
                if (!_running) { _running = true; launch = true; }
            }
        }
        if (overflow) { _stop.Cancel(); return false; }
        if (launch) _ = DrainAsync();
        return true;
    }

    internal void Complete()
    {
        lock (_gate) _sealed = true;
    }

    internal void Abort()
    {
        lock (_gate)
        {
            if (_aborted) return;
            _aborted = _sealed = true;
            _queue.Clear();
            _pendingBytes = _residentBytes = 0;
        }
        _stop.Cancel();
    }

    private void FailLocked(Exception error)
    {
        _failure ??= error;
        _sealed = true;
        _running = false;
        _queue.Clear();
        _pendingBytes = _residentBytes = 0;
    }

    private async Task DrainAsync()
    {
        try
        {
            while (true)
            {
                Batch batch;
                lock (_gate)
                {
                    if (_aborted || _failure != null || _queue.Count == 0)
                    {
                        _running = false;
                        return;
                    }
                    batch = _queue.Peek();
                }

                // A completed send may accept fewer bytes than requested.
                int remaining = batch.Length - batch.Offset;
                int sent = await _send(batch.Buffer.AsMemory(batch.Offset, remaining), _stop.Token).ConfigureAwait(false);
                if (sent <= 0 || sent > remaining)
                    throw new IOException($"Invalid socket send completion: {sent} of {remaining} bytes.");

                lock (_gate)
                {
                    if (_aborted || _failure != null) { _running = false; return; }
                    batch.Offset += sent;
                    _pendingBytes -= sent;
                    if (batch.Offset == batch.Length)
                    {
                        _queue.Dequeue();
                        _residentBytes -= batch.Buffer.Length;
                    }
                }
            }
        }
        catch (Exception error)
        {
            lock (_gate)
            {
                if (_aborted) { _running = false; return; }
                FailLocked(error);
            }
        }
    }
}
