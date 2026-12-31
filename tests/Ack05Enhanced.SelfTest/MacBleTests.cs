using Ack05Enhanced.MacOS;

internal static class MacBleTests
{
    internal static void Lifecycle()
    {
        foreach (var (count, name) in new[]
            { (0, "ACK05"), (2, "ACK05"), (1, "Other"), (1, null), (1, "ACK050"), (1, "XACK05") })
        {
            var link = new RecordingLink();
            using var session = new MacBleObservation(link, link.Log.Add);
            session.Found(count, name);
            if (!session.Ended || session.Error is null)
            {
                throw new InvalidOperationException("Missing or ambiguous ACK05 accepted.");
            }

            link.Expect("dispose");
        }

        string[] actions = ["connect", "discover", "subscribe 2", "subscribe 3"];
        for (var stop = 0; stop <= actions.Length; stop++)
        {
            var link = new RecordingLink();
            using var session = new MacBleObservation(link, link.Log.Add);
            Action[] callbacks =
            [
                () => session.Found(1, "XP-Pen ack05"), session.Connected,
                session.CharacteristicsReady, () => session.Subscribed(2),
            ];
            foreach (var callback in callbacks.Take(stop))
            {
                callback();
                callback();
            }

            session.Dispose();
            foreach (var callback in callbacks)
            {
                callback();
            }

            session.Subscribed(3);
            session.Received(2, []);
            session.Received(3, BleFixtures.HeldClockwise);
            session.Fail("late");
            session.Dispose();
            link.Expect([.. actions.Take(stop), "dispose"]);
            if (!session.Ended || session.StateNotifications != 0 || session.Acknowledgements != 0 ||
                session.Error is not null)
            {
                throw new InvalidOperationException("Late callbacks changed a cancelled session.");
            }
        }

        var failed = new RecordingLink();
        using var discovery = new MacBleObservation(failed, failed.Log.Add);
        discovery.Found(1, "ACK05");
        discovery.Connected();
        discovery.Fail("discovery failed");
        discovery.CharacteristicsReady();
        failed.Expect("connect", "discover", "dispose");
        if (discovery.Error != "discovery failed")
        {
            throw new InvalidOperationException("Discovery error was lost.");
        }

        var disconnected = new RecordingLink();
        using var live = new MacBleObservation(disconnected, disconnected.Log.Add);
        live.Found(1, "XP-Pen-ACK05_Remote");
        live.Connected();
        live.CharacteristicsReady();
        live.Subscribed(2);
        live.Subscribed(3);
        live.Received(3, BleFixtures.State(1));
        live.Fail("disconnected");
        live.Fail("duplicate disconnect");
        live.Dispose();
        live.Fail("late failure");
        live.Received(3, BleFixtures.State(0));
        disconnected.Expect("connect", "discover", "subscribe 2", "subscribe 3",
            "Subscribed. Waiting for raw state; no vendor command sent.", "K1 Down", "dispose");
        if (live.Error != "disconnected" || live.Frames != 1 || live.StateNotifications != 1 ||
            live.Transitions != 1 || live.SessionEnds != 0)
        {
            throw new InvalidOperationException("Disconnect after valid input must preserve the first failure.");
        }
    }

    internal static void Notifications()
    {
        CheckQuietSession();
        CheckEndDuringSetup();
        foreach (var end in new[] { BleFixtures.Reconnect, BleFixtures.Reconnect[..2] })
        {
            var link = new RecordingLink();
            using var session = new MacBleObservation(link, link.Log.Add);
            session.Found(1, "ACK05");
            session.Connected();
            session.CharacteristicsReady();
            session.Received(2, []);
            session.Subscribed(3);
            session.Received(3, BleFixtures.HeldClockwise);
            link.Expect("connect", "discover", "subscribe 2");
            session.Subscribed(2);
            session.Received(2, end);
            session.Received(3, BleFixtures.HeldClockwise);
            link.Expect("connect", "discover", "subscribe 2", "subscribe 3");
            session.Subscribed(3);
            session.Received(3, BleFixtures.HeldClockwise);
            session.Received(2, end);
            session.Received(2, BleFixtures.State(0));
            session.Received(3, []);
            session.Received(3, BleFixtures.Battery);
            session.Received(3, BleFixtures.State(0)[..9]);
            session.Received(3, BleFixtures.HeldClockwise);
            session.Received(3, BleFixtures.State(0, 2));
            session.Received(3, BleFixtures.State(4));
            session.Received(3, end);
            session.Received(3, BleFixtures.State(0));
            session.Received(2, []);
            link.Expect("connect", "discover", "subscribe 2", "subscribe 3",
                "Subscribed. Waiting for raw state; no vendor command sent.",
                "K1 Down", "RollerPress Down", "RollerClockwise Pulse", "RollerClockwise Pulse",
                "K1 Up", "RollerPress Up", "RollerCounterClockwise Pulse", "K3 Down", "dispose");
            if (!session.Ended || session.Error is not null || session.Acknowledgements != 4 ||
                session.StateNotifications != 9 || session.IgnoredStates != 3 || session.EarlySnapshots != 1 ||
                session.Frames != 4 || session.SessionEnds != 1 || session.Transitions != 8)
            {
                throw new InvalidOperationException("Incorrect BLE session boundary or notification totals.");
            }
        }
    }

    private static void CheckQuietSession()
    {
        var link = new RecordingLink();
        using var session = new MacBleObservation(link, link.Log.Add);
        session.Received(2, []);
        session.Found(1, "ACK05");
        session.Connected();
        session.CharacteristicsReady();
        session.Subscribed(2);
        session.Subscribed(3);
        session.Received(1, BleFixtures.Reconnect);
        if (session.StateNotifications != 0 || session.Acknowledgements != 0)
        {
            throw new InvalidOperationException("Counted callbacks outside an active channel.");
        }

        session.Received(3, BleFixtures.Battery);
        if (session.StateNotifications != 1 || session.IgnoredStates != 1 || session.Frames != 0)
        {
            throw new InvalidOperationException("Ignored state was mistaken for silence or input.");
        }

        session.Received(3, BleFixtures.State(0));
        session.Received(3, BleFixtures.State(0));
        session.Dispose();
        link.Expect("connect", "discover", "subscribe 2", "subscribe 3",
            "Subscribed. Waiting for raw state; no vendor command sent.", "dispose");
        if (session.StateNotifications != 3 || session.Frames != 2 || session.Transitions != 0 ||
            session.SessionEnds != 0)
        {
            throw new InvalidOperationException("Unchanged snapshots must not generate transitions.");
        }
    }

    private static void CheckEndDuringSetup()
    {
        var link = new RecordingLink();
        using var session = new MacBleObservation(link, link.Log.Add);
        session.Found(1, "ACK05");
        session.Connected();
        session.CharacteristicsReady();
        session.Subscribed(2);
        session.Received(3, BleFixtures.HeldClockwise);
        session.Received(3, BleFixtures.Reconnect);
        session.Subscribed(3);
        link.Expect("connect", "discover", "subscribe 2", "subscribe 3", "dispose");
        if (!session.Ended || session.StateNotifications != 2 || session.EarlySnapshots != 1 ||
            session.SessionEnds != 1 || session.Frames != 0 || session.Transitions != 0)
        {
            throw new InvalidOperationException("Early state changed the streaming result or lost the end marker.");
        }
    }

    private sealed class RecordingLink : IMacBleLink
    {
        internal List<string> Log { get; } = [];
        public void Connect() => Log.Add("connect");
        public void Discover() => Log.Add("discover");
        public void Subscribe(ushort characteristic) => Log.Add($"subscribe {characteristic}");
        public void Dispose() => Log.Add("dispose");

        internal void Expect(params string[] expected)
        {
            if (!Log.SequenceEqual(expected))
            {
                throw new InvalidOperationException($"Unexpected BLE observation: {string.Join(", ", Log)}");
            }
        }
    }
}
