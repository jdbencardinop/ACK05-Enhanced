using Ack05Enhanced.Core;

namespace Ack05Enhanced.Windows;

internal sealed class WindowsBleWatch(
    Func<CancellationToken, ValueTask<WindowsBleReportSource?>> open,
    IAck05InputSink sink,
    Action<string> report) : IAck05ReportSourceFactory, IAck05InputSink
{
    private WindowsBleReportSource? _source;
    private long _transitions;

    internal Task RunAsync(TimeSpan reconnectDelay, CancellationToken cancellationToken) =>
        new Ack05InputService(this, this,
            new Ack05InputServiceOptions(reconnectDelay, useKeymapLayers: true)).RunAsync(cancellationToken);

    public async ValueTask<IAck05ReportSource?> TryOpenAsync(CancellationToken cancellationToken)
    {
        _source = await open(cancellationToken);
        _transitions = 0;
        return _source;
    }

    public ValueTask OnConnectionStatusAsync(Ack05ConnectionStatus status, CancellationToken cancellationToken)
    {
        // The service disposes the source before either terminal status, including Ctrl+C.
        if (_source is not null && status.State is Ack05ConnectionState.Disconnected or Ack05ConnectionState.Stopped)
        {
            var counts = _source.Counts;
            _source = null;
            report($"BLE session: acknowledgements={counts.Acknowledgements}, state={counts.State}, " +
                $"ignored={counts.Ignored}, snapshots={counts.Snapshots}, session ends={counts.SessionEnds}, " +
                $"physical transitions={_transitions}.");
        }
        return sink.OnConnectionStatusAsync(status, cancellationToken);
    }

    public ValueTask OnInputAsync(LayerRoutedEvent input, CancellationToken cancellationToken)
    {
        if (input.Kind == LayerRouteKind.Input)
        {
            _transitions++;
        }
        return sink.OnInputAsync(input, cancellationToken);
    }

    // Preserve the raw observer's cleanup lines without counting them as physical releases.
    public ValueTask OnSessionResetAsync(IReadOnlyList<LayerRoutedEvent> releases) =>
        sink.OnSessionResetAsync(releases);
}
