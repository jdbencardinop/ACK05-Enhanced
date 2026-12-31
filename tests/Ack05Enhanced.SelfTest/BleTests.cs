using Ack05Enhanced.Core;

internal static class BleFixtures
{
    internal static byte[] State(ushort held, byte dial = 0) =>
        [0x02, 0xF0, (byte)held, (byte)(held >> 8), 0, 0, 0, dial, 0, 0];

    internal static byte[] HeldClockwise => [0x02, 0xF0, 1, 4, 0, 0, 0, 1, 0, 0];
    internal static byte[] Battery => [0x02, 0xF2, 80, 1];
    internal static byte[] Reconnect => [0x02, 0xF8, 0, 0, 0, 0, 0, 0, 0, 0];
}

internal static class BleTests
{
    internal static void Notifications()
    {
        static void Check(byte[] data, Ack05BleNotification expected,
            Ack05Snapshot snapshot = default, ushort channel = 3)
        {
            var result = Ack05BleProtocol.Decode(channel, data, out var actual);
            if (result != expected || actual != snapshot)
            {
                throw new InvalidOperationException(
                    $"BLE {channel:X4} {Convert.ToHexString(data)}: {result}, {actual}");
            }
        }

        for (var bit = 0; bit < 11; bit++)
        {
            var mask = (ushort)(1 << bit);
            Check(BleFixtures.State(mask), Ack05BleNotification.Snapshot, new(mask, RollerPulse.None));
        }

        Check(BleFixtures.HeldClockwise, Ack05BleNotification.Snapshot, new(0x401, RollerPulse.Clockwise));
        Check(BleFixtures.State(0x7FF, 2), Ack05BleNotification.Snapshot, new(0x7FF, RollerPulse.CounterClockwise));
        Check(BleFixtures.State(0), Ack05BleNotification.Snapshot);
        Check(BleFixtures.Reconnect, Ack05BleNotification.SessionEnd);
        Check(BleFixtures.Reconnect, Ack05BleNotification.Ignore, channel: 2);
        Check(BleFixtures.HeldClockwise, Ack05BleNotification.Ignore, channel: 2);
        Check(BleFixtures.Battery, Ack05BleNotification.Ignore);
        Check([], Ack05BleNotification.Ignore);
        Check([2], Ack05BleNotification.Ignore);
        Check([1, 0xF8], Ack05BleNotification.Ignore);
        Check(BleFixtures.State(0)[..9], Ack05BleNotification.Ignore);
        Check([.. BleFixtures.State(0), 0], Ack05BleNotification.Ignore);
        Check(BleFixtures.State(0x800), Ack05BleNotification.Ignore);
        Check(BleFixtures.State(0, 3), Ack05BleNotification.Ignore);
        Check(BleFixtures.State(0, 0xFF), Ack05BleNotification.Ignore);
        Check([2, 0xF0, 0, 0, 1, 0, 0, 0, 0, 0], Ack05BleNotification.Ignore);
    }

    internal static void Routing()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var sink = new RecordingInputSink(cancellation);
        var first = new SimulatedBleSource(
            BleFixtures.HeldClockwise, BleFixtures.Battery, BleFixtures.State(0)[..8],
            BleFixtures.HeldClockwise, BleFixtures.State(0, 2), BleFixtures.State(2),
            BleFixtures.Reconnect, BleFixtures.State(8));
        var second = new SimulatedBleSource(BleFixtures.State(4));
        var service = new Ack05InputService(
            new ScriptedReportSourceFactory(first, second), sink,
            new Ack05InputServiceOptions(TimeSpan.Zero, useKeymapLayers: true));
        service.RunAsync(cancellation.Token).GetAwaiter().GetResult();

        string[] expected =
        [
            "K1 Down", "RollerPress Down", "RollerClockwise Pulse", "RollerClockwise Pulse",
            "K1 Up", "RollerPress Up", "RollerCounterClockwise Pulse", "K2 Down", "K2 Up",
            "K3 Down", "K3 Up",
        ];
        var actual = sink.Events.Select(e => $"{e.Input.Control} {e.Input.InputType}").ToArray();
        if (!actual.SequenceEqual(expected) || sink.Events[8].TokenCanBeCanceled ||
            !sink.Events[4].TokenCanBeCanceled || !first.Disposed || !second.Disposed)
        {
            throw new InvalidOperationException($"Unexpected BLE session: {string.Join(", ", actual)}");
        }
    }

    private sealed class SimulatedBleSource(params byte[][] reports) : IAck05ReportSource
    {
        private int _index;
        public int InputReportLength => Ack05BleProtocol.StateFrameLength;
        public bool Disposed { get; private set; }

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            var report = reports[_index++];
            if (Ack05BleProtocol.Decode(3, report, out _) == Ack05BleNotification.SessionEnd)
            {
                return ValueTask.FromResult(0);
            }

            report.CopyTo(buffer.Span);
            return ValueTask.FromResult(report.Length);
        }

        public bool TryDecodeSnapshot(ReadOnlySpan<byte> report, out Ack05Snapshot snapshot) =>
            Ack05BleProtocol.Decode(3, report, out snapshot) == Ack05BleNotification.Snapshot;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
