using Ack05Enhanced.Core;
using Ack05Enhanced.Windows;

internal static class WindowsBleTests
{
    internal static async Task Notifications()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var connection = new Connection();
        await using var source = await WindowsBleReportSource.OpenAsync(connection, timeout.Token);
        Check(connection.Subscriptions.SequenceEqual(new ushort[] { 2, 3 }), "Subscribe ACK before state.");
        var buffer = new byte[source.InputReportLength];
        var session = new Ack05InputSession(new Ack05LayerRouter(modifier: null));
        async Task Expect(params string[] events)
        {
            var count = await source.ReadAsync(buffer, timeout.Token);
            Check(count == 10, "Expected one complete BLE state.");
            Check(source.TryDecodeSnapshot(buffer, out var snapshot), "BLE state did not decode.");
            var actual = session.ProcessSnapshot(snapshot).Select(e => $"{e.Control} {e.InputType}");
            Check(actual.SequenceEqual(events), "Unexpected BLE transitions.");
        }

        var frame = BleFixtures.HeldClockwise;
        connection.Send(frame);
        Array.Clear(frame);
        await Expect("K1 Down", "RollerPress Down", "RollerClockwise Pulse");
        connection.Send(BleFixtures.State(0), 2);
        connection.Send(BleFixtures.Reconnect, 2);
        connection.Send([]);
        connection.Send(BleFixtures.Battery);
        connection.Send(BleFixtures.State(0)[..8]);
        connection.Send(BleFixtures.State(0, 0xFF));
        connection.Send(BleFixtures.HeldClockwise);
        connection.Send(BleFixtures.State(0x401, 2));
        connection.Send(BleFixtures.State(0));
        await Expect("RollerClockwise Pulse");
        await Expect("RollerCounterClockwise Pulse");
        await Expect("K1 Up", "RollerPress Up");

        for (var bit = 0; bit < 11; bit++)
        {
            var name = bit == 10 ? "RollerPress" : $"K{bit + 1}";
            connection.Send(BleFixtures.State((ushort)(1 << bit)));
            connection.Send(BleFixtures.State(0));
            await Expect($"{name} Down");
            await Expect($"{name} Up");
        }
    }

    internal static async Task SessionBoundaries()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[10];
        foreach (var end in new byte[][] { [2, 0xF8], BleFixtures.Reconnect })
        {
            var connection = new Connection();
            await using var source = await WindowsBleReportSource.OpenAsync(connection, timeout.Token);
            connection.Send(BleFixtures.State(0));
            connection.Send(end);
            connection.Send(BleFixtures.State(1));
            Check(await source.ReadAsync(buffer, timeout.Token) == 0, "Stale frame escaped session end.");
        }

        var link = new Connection();
        await using var pending = await WindowsBleReportSource.OpenAsync(link, timeout.Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var read = pending.ReadAsync(buffer, stop.Token);
        stop.Cancel();
        await Throws<OperationCanceledException>(read.AsTask());
        var blocked = pending.ReadAsync(buffer, timeout.Token);
        link.Disconnect();
        Check(await blocked == 0, "Disconnect did not unblock the reader.");

        var busy = new Connection();
        await using var overflow = await WindowsBleReportSource.OpenAsync(busy, timeout.Token);
        for (var i = 0; i <= WindowsBleReportSource.QueueCapacity; i++)
        {
            busy.Send(BleFixtures.HeldClockwise);
        }
        await Throws<IOException>(overflow.ReadAsync(buffer, timeout.Token).AsTask());
    }

    internal static async Task SubscriptionCleanup()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        foreach (var step in new[] { "fail", "disconnect", "cancel" })
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            var connection = new Connection();
            connection.OnSubscribe = id =>
            {
                if (step == "fail" && id == 3) throw new IOException("Simulated subscription failure.");
                if (step == "disconnect") connection.Disconnect();
                if (step == "cancel") stop.Cancel();
            };
            var opening = WindowsBleReportSource.OpenAsync(connection, stop.Token).AsTask();
            if (step == "cancel") await Throws<OperationCanceledException>(opening);
            else await Throws<IOException>(opening);
            Check(connection.Subscriptions.Count == (step == "fail" ? 2 : 1), "Subscribed after setup ended.");
            Check(connection.Disposals == 1 && connection.Detached, "Leaked a partial subscription.");
        }

        var active = new Connection();
        var source = await WindowsBleReportSource.OpenAsync(active, timeout.Token);
        var read = source.ReadAsync(new byte[10], timeout.Token);
        await source.DisposeAsync();
        await source.DisposeAsync();
        Check(await read == 0 && active.Detached && active.Disposals == 1, "Dispose did not close exactly once.");
    }

    internal static async Task Reconnect()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first = new Connection();
        var second = new Connection();
        var oldSource = await WindowsBleReportSource.OpenAsync(first, timeout.Token);
        var newSource = await WindowsBleReportSource.OpenAsync(second, timeout.Token);
        var sink = new RecordingInputSink(timeout);
        var service = new Ack05InputService(new ScriptedReportSourceFactory(oldSource, newSource),
            sink, new Ack05InputServiceOptions(TimeSpan.Zero, useKeymapLayers: true));
        first.Send(BleFixtures.State(4));
        var running = service.RunAsync(timeout.Token);
        Check(sink.Events.Count == 1, "First session did not deliver K3.");
        first.Send([2, 0xF8]);
        first.Send(BleFixtures.State(0));
        second.Send(BleFixtures.State(4));
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        string[] expected = ["K3 Down True", "K3 Up False", "K3 Down True", "K3 Up False"];
        Check(sink.Events.Select(e => $"{e.Input.Control} {e.Input.InputType} {e.TokenCanBeCanceled}")
            .SequenceEqual(expected), "Reconnect lost a fresh press or replayed a deliberate release.");
        Check(first.Detached && second.Detached && first.Disposals == 1 && second.Disposals == 1,
            "Old BLE callbacks survived cleanup.");
    }

    private static async Task Throws<T>(Task task) where T : Exception
    {
        try
        {
            await task;
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Connection : IWindowsBleConnection
    {
        public event Action<ushort, ReadOnlyMemory<byte>>? Notification;
        public event Action<Exception?>? Closed;
        internal List<ushort> Subscriptions { get; } = [];
        internal Action<ushort>? OnSubscribe { get; set; }
        internal int Disposals { get; private set; }
        internal bool Detached => Notification is null && Closed is null;
        internal void Send(byte[] frame, ushort channel = 3) => Notification?.Invoke(channel, frame);
        internal void Disconnect() => Closed?.Invoke(null);

        public ValueTask SubscribeAsync(ushort characteristic, CancellationToken cancellationToken)
        {
            Subscriptions.Add(characteristic);
            OnSubscribe?.Invoke(characteristic);
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return ValueTask.CompletedTask;
        }
    }
}
