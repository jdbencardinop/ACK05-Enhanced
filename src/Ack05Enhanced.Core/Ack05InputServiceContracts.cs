namespace Ack05Enhanced.Core;

public interface IAck05ReportSource : IAsyncDisposable
{
    int InputReportLength { get; }

    ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken);

    /// <summary>False skips a report without changing held state. Zero bytes from ReadAsync ends the session.</summary>
    bool TryDecodeSnapshot(ReadOnlySpan<byte> report, out Ack05Snapshot snapshot) =>
        Ack05RawReportDecoder.TryDecode(report, out snapshot, out _);
}

public interface IAck05ReportSourceFactory
{
    ValueTask<IAck05ReportSource?> TryOpenAsync(
        CancellationToken cancellationToken);
}

public enum Ack05ConnectionState
{
    WaitingForDevice,
    Connected,
    Disconnected,
    Stopped,
}

public readonly record struct Ack05ConnectionStatus(
    Ack05ConnectionState State,
    string? Message = null);

public interface IAck05InputSink
{
    ValueTask OnConnectionStatusAsync(
        Ack05ConnectionStatus status,
        CancellationToken cancellationToken);

    ValueTask OnInputAsync(
        LayerRoutedEvent input,
        CancellationToken cancellationToken);

    /// <summary>
    /// Raw observers receive forced releases. Keymap sinks must cancel their own
    /// pending gestures instead of treating these as deliberate physical releases.
    /// </summary>
    async ValueTask OnSessionResetAsync(IReadOnlyList<LayerRoutedEvent> releases)
    {
        foreach (var release in releases)
        {
            await OnInputAsync(release, CancellationToken.None);
        }
    }
}

public sealed class Ack05InputServiceOptions
{
    public static Ack05InputServiceOptions Default { get; } = new(
        TimeSpan.FromSeconds(1),
        64);

    public Ack05InputServiceOptions(
        TimeSpan reconnectDelay,
        int minimumReportBufferSize = 64,
        Ack05LayerSwitchSettings? layerSwitch = null,
        bool useKeymapLayers = false)
    {
        if (reconnectDelay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(reconnectDelay),
                "Reconnect delay cannot be negative.");
        }

        if (minimumReportBufferSize < Ack05RawReportDecoder.MinimumReportLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(minimumReportBufferSize),
                $"Report buffer must be at least {Ack05RawReportDecoder.MinimumReportLength} bytes.");
        }

        ReconnectDelay = reconnectDelay;
        MinimumReportBufferSize = minimumReportBufferSize;
        LayerSwitch = layerSwitch ?? new Ack05LayerSwitchSettings();
        UseKeymapLayers = useKeymapLayers;
    }

    public TimeSpan ReconnectDelay { get; }

    public int MinimumReportBufferSize { get; }

    public Ack05LayerSwitchSettings LayerSwitch { get; }

    public bool UseKeymapLayers { get; }
}
