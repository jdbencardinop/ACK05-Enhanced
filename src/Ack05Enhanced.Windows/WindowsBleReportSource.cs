using System.Threading.Channels;
using Ack05Enhanced.Core;

namespace Ack05Enhanced.Windows;

internal interface IWindowsBleConnection : IAsyncDisposable
{
    event Action<ushort, ReadOnlyMemory<byte>>? Notification;
    event Action<Exception?>? Closed;
    ValueTask<byte[]> ReadPnpIdAsync(CancellationToken cancellationToken);
    ValueTask SubscribeAsync(ushort characteristic, CancellationToken cancellationToken);
}

internal readonly record struct WindowsBleNotificationCounts(
    long Acknowledgements, long Ignored, long Snapshots, long SessionEnds)
{
    internal long State => Ignored + Snapshots + SessionEnds;
}

internal sealed class WindowsBleReportSource : IAck05ReportSource
{
    private readonly IWindowsBleConnection _connection;
    private readonly object _sync = new();
    internal const int QueueCapacity = 64;
    private readonly Channel<byte[]> _frames = Channel.CreateBounded<byte[]>(QueueCapacity);
    private bool _ended;
    private Exception? _failure;
    private int _disposed;
    private long _acknowledgements;
    private long _ignored;
    private long _snapshots;
    private long _sessionEnds;

    private WindowsBleReportSource(IWindowsBleConnection connection)
    {
        _connection = connection;
        connection.Notification += OnNotification;
        connection.Closed += End;
    }

    public int InputReportLength => Ack05BleProtocol.StateFrameLength;

    internal WindowsBleNotificationCounts Counts
    {
        get
        {
            lock (_sync)
            {
                return new(_acknowledgements, _ignored, _snapshots, _sessionEnds);
            }
        }
    }

    internal static async ValueTask<WindowsBleReportSource> OpenAsync(
        IWindowsBleConnection connection, CancellationToken cancellationToken, bool verifyModel = false)
    {
        var source = new WindowsBleReportSource(connection);
        try
        {
            if (verifyModel)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pnpId = await connection.ReadPnpIdAsync(cancellationToken);
                if (!WindowsBleDiscovery.MatchesAck05(pnpId))
                {
                    throw new IOException("Shortcut Remote did not report the expected ACK05 model.");
                }
                source.ThrowIfEnded();
            }

            // Some revisions do not stream state unless acknowledgements are subscribed first.
            foreach (var id in new[] { Ack05BleProtocol.Acknowledgement, Ack05BleProtocol.State })
            {
                cancellationToken.ThrowIfCancellationRequested();
                await connection.SubscribeAsync(id, cancellationToken);
                source.ThrowIfEnded();
            }

            cancellationToken.ThrowIfCancellationRequested();
            return source;
        }
        catch
        {
            await source.DisposeAsync();
            throw;
        }
    }

    private void ThrowIfEnded()
    {
        lock (_sync)
        {
            if (_ended)
            {
                throw _failure ?? new IOException("BLE session ended during setup.");
            }
        }
    }

    private void OnNotification(ushort characteristic, ReadOnlyMemory<byte> value)
    {
        lock (_sync)
        {
            if (_ended)
            {
                return;
            }

            if (characteristic == Ack05BleProtocol.Acknowledgement)
            {
                _acknowledgements++;
                return;
            }
            if (characteristic != Ack05BleProtocol.State)
            {
                return;
            }

            switch (Ack05BleProtocol.Decode(characteristic, value.Span, out _))
            {
                case Ack05BleNotification.Ignore:
                    _ignored++;
                    break;
                case Ack05BleNotification.SessionEnd:
                    _sessionEnds++;
                    End(null);
                    break;
                case Ack05BleNotification.Snapshot:
                    _snapshots++;
                    if (!_frames.Writer.TryWrite(value.ToArray()))
                    {
                        // Dropping one transition could leave a key held indefinitely.
                        End(new IOException("BLE input queue overflow. Reconnecting."));
                    }
                    break;
            }
        }
    }

    private void End(Exception? failure)
    {
        lock (_sync)
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            _failure = failure;
            _frames.Writer.TryComplete();
        }
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (buffer.Length < InputReportLength)
        {
            throw new ArgumentException("Buffer cannot hold a BLE state frame.", nameof(buffer));
        }

        await _frames.Reader.WaitToReadAsync(cancellationToken);
        lock (_sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_failure is not null)
            {
                throw _failure;
            }

            // Do not drain queued input after a disconnect or a session-end marker.
            if (_ended)
            {
                return 0;
            }

            if (!_frames.Reader.TryRead(out var frame))
            {
                throw new InvalidOperationException("Only one BLE reader is supported.");
            }

            frame.CopyTo(buffer.Span);
            return frame.Length;
        }
    }

    public bool TryDecodeSnapshot(ReadOnlySpan<byte> report, out Ack05Snapshot snapshot) =>
        Ack05BleProtocol.Decode(Ack05BleProtocol.State, report, out snapshot) ==
            Ack05BleNotification.Snapshot;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        End(null);
        _connection.Notification -= OnNotification;
        _connection.Closed -= End;
        await _connection.DisposeAsync();
    }
}
