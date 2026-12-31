using Ack05Enhanced.Core;
using Ack05Enhanced.Windows;

internal static class WindowsBleTests
{
    internal static void Discovery()
    {
        foreach (var options in new string[][]
        {
            [], ["--shortcut-remote"], ["--shortcut-remote", "--subscribe"],
            ["--subscribe", "--subscribe"], ["--subscribe", "--enable-bitmask"],
            ["--subscribe", "--shortcut-remote", "--allow-sendinput"],
        })
        {
            Check(WindowsBleDiscovery.FromOptions(options) is null, "Accepted invalid BLE options.");
        }

        var normal = WindowsBleDiscovery.FromOptions(["--subscribe"])!;
        var shortcut = WindowsBleDiscovery.FromOptions(["--subscribe", "--shortcut-remote"])!;
        Check(!normal.ShortcutRemote && shortcut.ShortcutRemote, "Selected the wrong discovery mode.");

        var flags = new Dictionary<string, object>
        {
            ["System.Devices.Aep.IsPaired"] = true,
            ["System.Devices.Aep.IsConnected"] = true,
        };
        var remote = WindowsBleEndpoint.FromProperties("one", "Shortcut Remote", flags);
        var named = new WindowsBleEndpoint("two", "XP-Pen-ack05_BT", true, false);
        Check(normal.Select([remote]) is null && shortcut.Select([named]) is null, "Unexpected name fallback.");
        Check(normal.Select([remote, named]) == "two", "Lost existing token or required a connection.");
        Check(normal.Select([named with { Name = "ACK050" }, named with { Name = "XACK05" }]) is null,
            "Matched a partial model name.");
        Check(shortcut.Select([remote with { Name = "My Shortcut Remote" }]) is null, "Matched a partial alias.");
        Check(shortcut.Select([remote with { IsPaired = false }]) is null, "Matched an unpaired alias.");
        Check(normal.Select([named with { IsPaired = false }]) is null, "Matched an unpaired model.");
        flags.Remove("System.Devices.Aep.IsPaired");
        Check(shortcut.Select([WindowsBleEndpoint.FromProperties("one", remote.Name, flags)]) is null,
            "Missing pairing flag was accepted.");
        flags["System.Devices.Aep.IsPaired"] = true;
        flags["System.Devices.Aep.IsConnected"] = "true";
        Refuse(shortcut, WindowsBleEndpoint.FromProperties("one", remote.Name, flags));
        Refuse(shortcut, remote with { Id = "replacement" });
        Refuse(normal, named, named with { Id = "three" });
        Refuse(shortcut, remote, remote with { Id = "three", IsConnected = false });
        Check(shortcut.Select([named, remote]) == "one", "Missed the paired and connected alias.");
        Check(shortcut.Select([]) is null, "Did not wait after disconnect.");
        Refuse(shortcut, remote with { Id = "other" });
        Check(shortcut.Select([remote with { Name = "SHORTCUT REMOTE" }]) == "one", "Lost the original remote.");

        static void Refuse(WindowsBleDiscovery discovery, params WindowsBleEndpoint[] endpoints)
        {
            try
            {
                discovery.Select(endpoints);
            }
            catch (IOException)
            {
                return;
            }
            throw new InvalidOperationException("Did not refuse an ambiguous, disconnected or changed device.");
        }
    }

    internal static async Task ModelVerification()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var shortcut = WindowsBleDiscovery.FromOptions(["--subscribe", "--shortcut-remote"])!;
        var remote = new WindowsBleEndpoint("one", "Shortcut Remote", true, true);
        var named = new WindowsBleEndpoint("two", "ACK05", true, false);
        var normal = WindowsBleDiscovery.FromOptions(["--subscribe"])!;
        var conventional = new Connection();
        await using (var source = await normal.TryOpenAsync([remote, named], (id, _) =>
        {
            Check(id == named.Id, "Opened the wrong device.");
            return Task.FromResult<IWindowsBleConnection>(conventional);
        }, timeout.Token))
        {
            Check(source is not null && conventional.ModelReads == 0, "Unexpected model check on ACK05.");
        }
        await Throws<IOException>(shortcut.TryOpenAsync([remote, remote with { Id = "other" }],
            (_, _) => throw new InvalidOperationException("Opened an ambiguous device."), timeout.Token).AsTask());

        byte[] model = [2, (byte)(HidDeviceInfo.Ack05VendorId & 255), (byte)(HidDeviceInfo.Ack05VendorId >> 8),
            (byte)(HidDeviceInfo.Ack05ProductId & 255), (byte)(HidDeviceInfo.Ack05ProductId >> 8), 0, 1];
        foreach (var invalid in new byte[][]
        {
            [], model[..6], [.. model, 0], [1, .. model[1..]], [2, 0, 0, .. model[3..]],
            [.. model[..3], 0, 0, 0, 1],
        })
        {
            var mismatch = new Connection { OnReadModel = () => invalid };
            await Throws<IOException>(Open(mismatch));
            CheckRejected(mismatch);
        }

        var failed = new Connection { OnReadModel = () => throw new IOException("Read failed.") };
        await Throws<IOException>(Open(failed));
        CheckRejected(failed);
        var closed = new Connection();
        closed.OnReadModel = () => { closed.Disconnect(); return model; };
        await Throws<IOException>(Open(closed));
        CheckRejected(closed);

        var matching = new Connection { OnReadModel = () => model };
        await using (await Open(matching))
        {
            Check(matching.ModelReads == 1 && matching.Subscriptions.SequenceEqual(new ushort[] { 2, 3 }),
                "Expected model verification followed by both subscriptions.");
        }

        var reconnect = new Connection { OnReadModel = () => [] };
        await Throws<IOException>(Open(reconnect));
        CheckRejected(reconnect);

        var canceled = new Connection();
        canceled.OnReadModel = () => { timeout.Cancel(); return model; };
        await Throws<OperationCanceledException>(Open(canceled));
        CheckRejected(canceled);

        Task<WindowsBleReportSource?> Open(Connection link) =>
            shortcut.TryOpenAsync([named, remote], (id, _) =>
            {
                Check(id == remote.Id, "Opened a different device in alias mode.");
                return Task.FromResult<IWindowsBleConnection>(link);
            }, timeout.Token).AsTask();

        static void CheckRejected(Connection link) =>
            Check(link.ModelReads == 1 && link.Subscriptions.Count == 0 && link.Disposals == 1 && link.Detached,
                "Unverified remote was subscribed or leaked.");
    }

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
            connection.Send([], 2);
            Check(source.Counts == new WindowsBleNotificationCounts(0, 0, 1, 1),
                "Session end must freeze the counts, including the invalidated snapshot.");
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
        Check(pending.Counts == default, "A silent disconnect is not a session-end notification.");

        var busy = new Connection();
        await using var overflow = await WindowsBleReportSource.OpenAsync(busy, timeout.Token);
        for (var i = 0; i <= WindowsBleReportSource.QueueCapacity; i++)
        {
            busy.Send(BleFixtures.HeldClockwise);
        }
        await Throws<IOException>(overflow.ReadAsync(buffer, timeout.Token).AsTask());
        Check(overflow.Counts.Snapshots == WindowsBleReportSource.QueueCapacity + 1,
            "The snapshot that caused overflow was received, even though it was not delivered.");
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

    internal static async Task SessionCounts()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var quiet = new Connection();
        var active = new Connection();
        var ignoredOnly = await WindowsBleReportSource.OpenAsync(quiet, timeout.Token);
        for (var i = 0; i < 8; i++)
        {
            quiet.Send(BleFixtures.Battery);
        }
        quiet.Disconnect();

        active.OnSubscribe = id => active.Send([], id);
        var inputSource = await WindowsBleReportSource.OpenAsync(active, timeout.Token);
        active.Send(BleFixtures.Reconnect, 2);
        active.Send(BleFixtures.State(1), 99);
        active.Send(BleFixtures.State(1)[..8]);
        active.Send(BleFixtures.HeldClockwise);
        active.Send(BleFixtures.HeldClockwise);
        active.Send(BleFixtures.State(1));
        active.Send(BleFixtures.State(1));
        active.Send(BleFixtures.State(0));
        active.Send(BleFixtures.State(4));

        var sink = new RecordingInputSink(timeout);
        var summaries = new List<string>();
        var attempts = 0;
        var watch = new WindowsBleWatch(_ => ++attempts switch
        {
            1 => ValueTask.FromResult<WindowsBleReportSource?>(null),
            2 => ValueTask.FromException<WindowsBleReportSource?>(new IOException("Setup failed.")),
            3 => ValueTask.FromResult<WindowsBleReportSource?>(ignoredOnly),
            4 => ValueTask.FromResult<WindowsBleReportSource?>(inputSource),
            _ => throw new InvalidOperationException("Unexpected reconnect."),
        }, sink, summaries.Add);

        // The recording sink cancels on K3 Down in the second connected session.
        await watch.RunAsync(TimeSpan.Zero, timeout.Token);
        Check(attempts == 4, "Cancellation must not start another connection attempt.");
        Check(summaries.SequenceEqual(new[]
        {
            "BLE session: acknowledgements=0, state=8, ignored=8, snapshots=0, session ends=0, physical transitions=0.",
            "BLE session: acknowledgements=2, state=8, ignored=2, snapshots=6, session ends=0, physical transitions=7.",
        }), "Expected one counts-only summary per connected session, not per discovery attempt.");
        Check(sink.Events.Count == 8 && !sink.Events[^1].TokenCanBeCanceled &&
            sink.Events[^1].Input.InputType == PhysicalEventType.Up, "Missing final cleanup release.");
    }

    internal static async Task Reconnect()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first = new Connection();
        var second = new Connection();
        var oldSource = await WindowsBleReportSource.OpenAsync(first, timeout.Token);
        var newSource = await WindowsBleReportSource.OpenAsync(second, timeout.Token);
        var sink = new RecordingInputSink(timeout);
        var sources = new Queue<WindowsBleReportSource>([oldSource, newSource]);
        var summaries = new List<string>();
        var watch = new WindowsBleWatch(_ => ValueTask.FromResult<WindowsBleReportSource?>(sources.Dequeue()),
            sink, summaries.Add);
        first.Send(BleFixtures.State(4));
        var running = watch.RunAsync(TimeSpan.Zero, timeout.Token);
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
        Check(summaries.SequenceEqual(new[]
        {
            "BLE session: acknowledgements=0, state=2, ignored=0, snapshots=1, session ends=1, physical transitions=1.",
            "BLE session: acknowledgements=0, state=1, ignored=0, snapshots=1, session ends=0, physical transitions=1.",
        }), "Counted cleanup as input or carried counts across reconnect.");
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
        internal Func<byte[]>? OnReadModel { get; set; }
        internal int ModelReads { get; private set; }
        internal Action<ushort>? OnSubscribe { get; set; }
        internal int Disposals { get; private set; }
        internal bool Detached => Notification is null && Closed is null;
        internal void Send(byte[] frame, ushort channel = 3) => Notification?.Invoke(channel, frame);
        internal void Disconnect() => Closed?.Invoke(null);

        public ValueTask<byte[]> ReadPnpIdAsync(CancellationToken cancellationToken)
        {
            ModelReads++;
            return ValueTask.FromResult(OnReadModel?.Invoke() ??
                throw new InvalidOperationException("Unexpected PnP ID read."));
        }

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
