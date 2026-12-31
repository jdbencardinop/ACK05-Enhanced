using Ack05Enhanced.Core;

namespace Ack05Enhanced.MacOS;

public interface IMacBleLink : IDisposable
{
    void Connect();
    void Discover();
    void Subscribe(ushort characteristic);
}

/// <summary>One observation, serialized with its link callbacks on the main queue.</summary>
public sealed class MacBleObservation(IMacBleLink link, Action<string> report) : IDisposable
{
    private enum Phase { Waiting, Connecting, Discovering, Acknowledgement, State, Streaming, Ended }

    private Phase _phase;
    private readonly Ack05TransitionTracker _tracker = new();

    public bool Ended => _phase == Phase.Ended;
    public int Acknowledgements { get; private set; }
    public int StateNotifications => IgnoredStates + EarlySnapshots + Frames + SessionEnds;
    public int IgnoredStates { get; private set; }
    public int EarlySnapshots { get; private set; }
    public int Frames { get; private set; }
    public int SessionEnds { get; private set; }
    public int Transitions { get; private set; }
    public string? Error { get; private set; }

    public void Found(int connectedServiceMatches, string? name)
    {
        if (_phase != Phase.Waiting)
        {
            return;
        }

        // FFE0 is also used by unrelated peripherals. Never pick the first match.
        if (connectedServiceMatches != 1 ||
            name?.Split(' ', '-', '_').Contains("ACK05", StringComparer.OrdinalIgnoreCase) != true)
        {
            Fail("Expected one system-connected FFE0 peripheral with ACK05 as a separate word in its name.");
            return;
        }

        _phase = Phase.Connecting;
        link.Connect();
    }

    public void Connected()
    {
        if (_phase == Phase.Connecting)
        {
            _phase = Phase.Discovering;
            link.Discover();
        }
    }

    public void CharacteristicsReady()
    {
        if (_phase == Phase.Discovering)
        {
            _phase = Phase.Acknowledgement;
            link.Subscribe(Ack05BleProtocol.Acknowledgement);
        }
    }

    public void Subscribed(ushort characteristic)
    {
        if (_phase == Phase.Acknowledgement && characteristic == Ack05BleProtocol.Acknowledgement)
        {
            _phase = Phase.State;
            link.Subscribe(Ack05BleProtocol.State);
        }
        else if (_phase == Phase.State && characteristic == Ack05BleProtocol.State)
        {
            _phase = Phase.Streaming;
            report("Subscribed. Waiting for raw state; no vendor command sent.");
        }
    }

    public void Received(ushort characteristic, ReadOnlySpan<byte> data)
    {
        if (characteristic == Ack05BleProtocol.Acknowledgement &&
            _phase is Phase.Acknowledgement or Phase.State or Phase.Streaming)
        {
            Acknowledgements++;
            return;
        }

        if (characteristic != Ack05BleProtocol.State || _phase is not (Phase.State or Phase.Streaming))
        {
            return;
        }

        switch (Ack05BleProtocol.Decode(characteristic, data, out var snapshot))
        {
            case Ack05BleNotification.Ignore:
                IgnoredStates++;
                break;
            case Ack05BleNotification.SessionEnd:
                SessionEnds++;
                Dispose();
                break;
            case Ack05BleNotification.Snapshot when _phase == Phase.State:
                // A value may arrive before CoreBluetooth confirms the subscription.
                EarlySnapshots++;
                break;
            case Ack05BleNotification.Snapshot:
                Frames++;
                foreach (var input in _tracker.Apply(snapshot))
                {
                    Transitions++;
                    report($"{input.Control} {input.Type}");
                }
                break;
        }
    }

    public void Fail(string reason)
    {
        if (!Ended)
        {
            Error = reason;
            Dispose();
        }
    }

    public void Dispose()
    {
        if (Ended)
        {
            return;
        }

        _phase = Phase.Ended;
        link.Dispose();
    }
}
