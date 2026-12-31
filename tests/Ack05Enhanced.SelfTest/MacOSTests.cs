using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS;

internal static class MacOSTests
{
    internal static void RadialOverlay()
    {
        const Ack05RadialMenuPosition cursor = Ack05RadialMenuPosition.Cursor;
        const Ack05RadialMenuPosition center = Ack05RadialMenuPosition.ActiveMonitorCenter;
        Assert(MacRadialOverlay.Place(cursor, 640, 420, 0, 40, 1400, 840) == (380, 160, 520),
            "an interior pointer should stay centered");
        Assert(MacRadialOverlay.Place(cursor, -1600, -900, -1600, -870, 1600, 850) == (-1584, -854, 520),
            "clamp left and bottom against the visible frame, not the screen origin");
        Assert(MacRadialOverlay.Place(cursor, 0, 0, -1600, -870, 1600, 850) == (-536, -556, 520),
            "clamp right and top with a 16-point margin");
        Assert(MacRadialOverlay.Place(center, -1599, -850, -1600, -870, 1600, 850) == (-1060, -705, 520),
            "monitor center ignores the pointer offset");
        Assert(MacRadialOverlay.Place(cursor, 0, 900, 0, 0, 800, 480) == (16, 16, 448),
            "shrink the entire square to fit a short display");

        foreach (var count in new[] { 4, 6, 8 })
        {
            var menu = new Ack05RadialMenuDefinition
            {
                Id = "media", Name = "Media", Position = center,
                Segments = Enumerable.Range(1, count).Select(i => new Ack05RadialMenuSegment
                {
                    Label = $"Slot {i}", Action = i == count ? Ack05Action.ToggleLayer(1) : Ack05Action.Disabled(),
                }).ToArray(),
            };
            var preview = MacRadialOverlay.Preview(menu, count - 1);
            Assert(preview.IsOpen && preview.Name == menu.Name && preview.Position == center &&
                preview.SelectedIndex == count - 1 && preview.Labels.Length == count &&
                preview.Labels[^1] == $"Slot {count}" && preview.ActionKinds[^1] == Ack05ActionKind.ToggleLayer,
                "preview preserves the clockwise order and selection");
            preview.Labels[0] = "Changed";
            Assert(menu.Segments[0].Label == "Slot 1" && MacRadialOverlay.Preview(menu, -1).SelectedIndex == -1,
                "the presentation snapshot must be independent of the document");
            AssertThrows<ArgumentOutOfRangeException>(() => MacRadialOverlay.Preview(menu, count),
                "an out-of-range preview selection must be rejected");
        }
    }

    internal static void KeyMapCoverage()
    {
        var unsupported = new HashSet<Ack05KeyboardKey>
        {
            Ack05KeyboardKey.F21,
            Ack05KeyboardKey.F22,
            Ack05KeyboardKey.F23,
            Ack05KeyboardKey.F24,
            Ack05KeyboardKey.MediaStop,
        };

        // Apple's HID translation maps these PC keys onto F13-F15.
        var aliases = new HashSet<Ack05KeyboardKey>
        {
            Ack05KeyboardKey.PrintScreen,
            Ack05KeyboardKey.ScrollLock,
            Ack05KeyboardKey.Pause,
        };

        var codes = new Dictionary<ushort, Ack05KeyboardKey>();
        foreach (var key in Enum.GetValues<Ack05KeyboardKey>())
        {
            var mapping = MacKeyCodeMap.Get(key);
            Assert(
                (mapping.Kind == MacKeyKind.Unsupported) == unsupported.Contains(key),
                $"{key} support should match the documented macOS gaps");
            if (mapping.Kind is MacKeyKind.Key or MacKeyKind.Modifier && !aliases.Contains(key))
            {
                Assert(
                    codes.TryAdd(mapping.KeyCode, key),
                    $"{key} reuses macOS key code 0x{mapping.KeyCode:X2} of {codes.GetValueOrDefault(mapping.KeyCode)}");
            }
        }

        AssertKey(Ack05KeyboardKey.A, 0x00);
        AssertKey(Ack05KeyboardKey.Z, 0x06);
        AssertKey(Ack05KeyboardKey.Digit0, 0x1D);
        AssertKey(Ack05KeyboardKey.Digit1, 0x12);
        AssertKey(Ack05KeyboardKey.Enter, 0x24);
        AssertKey(Ack05KeyboardKey.Space, 0x31);
        AssertKey(Ack05KeyboardKey.F1, 0x7A);
        AssertKey(Ack05KeyboardKey.F20, 0x5A);
        AssertKey(Ack05KeyboardKey.Numpad9, 0x5C);
        AssertKey(Ack05KeyboardKey.PrintScreen, MacKeyCodeMap.Get(Ack05KeyboardKey.F13).KeyCode);

        var left = MacKeyCodeMap.Get(Ack05KeyboardKey.ArrowLeft);
        Assert(
            left.KeyCode == 0x7B &&
            left.Flags == (MacKeyCodeMap.FlagSecondaryFn | MacKeyCodeMap.FlagNumericPad),
            "arrows should carry the Fn and numeric pad attributes macOS sets");
        Assert(
            MacKeyCodeMap.Get(Ack05KeyboardKey.LeftWindows).KeyCode == 0x37 &&
            MacKeyCodeMap.Get(Ack05KeyboardKey.RightWindows).KeyCode == 0x36,
            "Windows keys should map to Command");

        AssertMedia(Ack05KeyboardKey.VolumeUp, MacKeyCodeMap.MediaSoundUp);
        AssertMedia(Ack05KeyboardKey.VolumeDown, MacKeyCodeMap.MediaSoundDown);
        AssertMedia(Ack05KeyboardKey.VolumeMute, MacKeyCodeMap.MediaMute);
        AssertMedia(Ack05KeyboardKey.MediaPlayPause, MacKeyCodeMap.MediaPlay);
        AssertMedia(Ack05KeyboardKey.MediaNext, MacKeyCodeMap.MediaNext);
        AssertMedia(Ack05KeyboardKey.MediaPrevious, MacKeyCodeMap.MediaPrevious);
    }

    internal static void ModifierFlags()
    {
        var state = new MacModifierState();
        const ulong shift = MacKeyCodeMap.FlagShift;
        const ulong nonCoalesced = MacKeyCodeMap.FlagNonCoalesced;

        state.Apply(Ack05KeyboardKey.LeftShift, down: true);
        Assert(
            state.SyntheticFlags == (shift | MacKeyCodeMap.DeviceLeftShift),
            "left shift should set Shift and the left device bit");
        state.Apply(Ack05KeyboardKey.RightShift, down: true);
        state.Apply(Ack05KeyboardKey.LeftShift, down: false);
        Assert(
            state.SyntheticFlags == (shift | MacKeyCodeMap.DeviceRightShift),
            "releasing left shift must keep Shift while right shift is held");
        state.Apply(Ack05KeyboardKey.RightShift, down: false);
        Assert(state.SyntheticFlags == 0, "releasing both shifts should clear Shift");

        state.Apply(Ack05KeyboardKey.LeftWindows, down: true);
        var composed = state.Compose(
            hardwareFlags: MacKeyCodeMap.FlagAlternate | MacKeyCodeMap.FlagNumericPad,
            keyFlags: MacKeyCodeMap.FlagSecondaryFn);
        Assert(
            composed == (MacKeyCodeMap.FlagCommand | MacKeyCodeMap.DeviceLeftCommand |
                MacKeyCodeMap.FlagAlternate | MacKeyCodeMap.FlagSecondaryFn | nonCoalesced),
            "compose should merge physical modifiers, drop stale key attributes, and add the key's own attributes");

        AssertThrows<ArgumentException>(
            () => state.Apply(Ack05KeyboardKey.A, down: true),
            "non-modifier keys should be rejected");
    }

    internal static void MediaKeyEncoding()
    {
        Assert(
            MacMediaKeyEvent.Data1(MacKeyCodeMap.MediaPlay, down: true) == 0x100A00,
            "play/pause down should encode NX_KEYTYPE_PLAY with key-down state");
        Assert(
            MacMediaKeyEvent.Data1(MacKeyCodeMap.MediaPlay, down: false) == 0x100B00,
            "play/pause up should encode the key-up state");
        Assert(
            MacMediaKeyEvent.Data1(MacKeyCodeMap.MediaSoundUp, down: true) == 0x000A00,
            "volume up down should encode NX_KEYTYPE_SOUND_UP");
        Assert(
            MacMediaKeyEvent.ModifierFlags(down: true) == 0xA00 &&
            MacMediaKeyEvent.ModifierFlags(down: false) == 0xB00,
            "media modifier flags should mirror the key state");
    }

    internal static void RawModeCommand()
    {
        var command = MacAck05Commands.CreateBitmaskModeReport(maxOutputReportSize: 0);
        Assert(
            command.Length == 32 &&
            command[0] == 0x02 && command[1] == 0xB0 && command[2] == 0x04 &&
            command.Skip(3).All(value => value == 0),
            "raw mode should be 02 B0 04 padded to 32 bytes");
        Assert(
            MacAck05Commands.CreateBitmaskModeReport(64).Length == 64 &&
            MacAck05Commands.CreateBitmaskModeReport(5).Length == 32 &&
            MacAck05Commands.CreateBitmaskModeReport(4096).Length == 32,
            "raw mode should use the device output size only when it is plausible");
    }

    internal static void OpenTargetLauncher()
    {
        var started = new List<System.Diagnostics.ProcessStartInfo>();
        var existing = new HashSet<string> { "/Applications/Example.app", "/tmp/ack05 test/-dash" };
        var launcher = new OpenCommandTargetLauncher(started.Add, existing.Contains);

        launcher.Open("https://example.com/a?b=c");
        launcher.Open("/Applications/Example.app");
        launcher.Open("/tmp/ack05 test/-dash");
        Assert(started.Count == 3, "each Open should start exactly one process");
        Assert(
            started.All(info => info.FileName == OpenCommandTargetLauncher.OpenCommand && !info.UseShellExecute),
            "targets should run through /usr/bin/open without a shell");
        AssertSequence(started[0].ArgumentList, "https://example.com/a?b=c");
        AssertSequence(started[1].ArgumentList, "--", "/Applications/Example.app");
        AssertSequence(started[2].ArgumentList, "--", "/tmp/ack05 test/-dash");

        AssertThrows<ArgumentException>(
            () => launcher.Open(@"C:\Tools\Example\Example.exe"),
            "Windows paths should fail clearly on macOS");
        AssertThrows<ArgumentException>(
            () => launcher.Open("relative/path"),
            "relative paths should be rejected");
        AssertThrows<ArgumentException>(
            () => launcher.Open("file:///Applications/Example.app"),
            "only http and https URLs should be passed through");
        AssertThrows<FileNotFoundException>(
            () => launcher.Open("/Applications/Missing.app"),
            "missing paths should be reported");
        Assert(started.Count == 3, "rejected targets must not start a process");

        Environment.SetEnvironmentVariable("ACK05_SELFTEST_DIR", "/Applications");
        try
        {
            Assert(
                OpenCommandTargetLauncher.ExpandWindowsStyleVariables("%ACK05_SELFTEST_DIR%/Example.app") ==
                    "/Applications/Example.app" &&
                OpenCommandTargetLauncher.ExpandWindowsStyleVariables("%ACK05_SELFTEST_MISSING%/x") ==
                    "%ACK05_SELFTEST_MISSING%/x",
                "%VAR% should expand like Windows and leave unknown variables unchanged");
        }
        finally
        {
            Environment.SetEnvironmentVariable("ACK05_SELFTEST_DIR", null);
        }
    }

    internal static void UnsupportedKeyDetection()
    {
        Assert(
            MacKeyCodeMap.FindUnsupportedKeys(Ack05Configuration.CreateDefault()).Count == 0,
            "the default configuration should be fully supported on macOS");

        var configuration = new Ack05Configuration
        {
            Profiles =
            [
                new Ack05Profile
                {
                    Id = "default",
                    Name = "Default",
                    Layers =
                    [
                        new Ack05Layer
                        {
                            Index = 0,
                            Bindings =
                            [
                                new Ack05Binding
                                {
                                    Control = Ack05Control.K1,
                                    Action = Ack05Action.KeyboardChord(
                                        Ack05KeyboardKey.LeftControl,
                                        Ack05KeyboardKey.F21),
                                },
                                new Ack05Binding
                                {
                                    Control = Ack05Control.K2,
                                    Action = Ack05Action.KeyboardChord(Ack05KeyboardKey.MediaStop),
                                },
                                new Ack05Binding
                                {
                                    Control = Ack05Control.K3,
                                    Action = Ack05Action.KeyboardChord(Ack05KeyboardKey.MediaPlayPause),
                                },
                            ],
                        },
                        new Ack05Layer { Index = 1, Bindings = [] },
                    ],
                },
            ],
        };

        AssertSequence(
            MacKeyCodeMap.FindUnsupportedKeys(configuration),
            Ack05KeyboardKey.F21,
            Ack05KeyboardKey.MediaStop);
    }

    internal static void ReverseKeyLookup()
    {
        foreach (var key in Enum.GetValues<Ack05KeyboardKey>())
        {
            var mapping = MacKeyCodeMap.Get(key);
            if (mapping.Kind is not (MacKeyKind.Key or MacKeyKind.Modifier))
            {
                continue;
            }

            Assert(MacKeyCodeMap.TryGetKey(mapping.KeyCode, out var found), $"{key} code should reverse-map");
            Assert(MacKeyCodeMap.Get(found).KeyCode == mapping.KeyCode, $"{key} should round-trip by key code");
        }

        Assert(MacKeyCodeMap.TryGetKey(0x00, out var a) && a == Ack05KeyboardKey.A, "0x00 should be A");
        Assert(MacKeyCodeMap.TryGetKey(0x37, out var command) && command == Ack05KeyboardKey.LeftWindows,
            "0x37 should be left Command");
        Assert(MacKeyCodeMap.TryGetKey(0x69, out var f13) && f13 == Ack05KeyboardKey.F13,
            "shared PrintScreen/F13 code should prefer F13");
        Assert(!MacKeyCodeMap.TryGetKey(0xFF, out _), "an unknown code should not map");
    }

    internal static void NativeBindings()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var failures = MacEventSelfCheck.Run().Where(result => !result.Passed).ToArray();
        Assert(
            failures.Length == 0,
            $"native checks failed: {string.Join("; ", failures.Select(result => $"{result.Name}: {result.Detail}"))}");
    }

    private static void AssertKey(Ack05KeyboardKey key, ushort expected)
    {
        var mapping = MacKeyCodeMap.Get(key);
        Assert(
            mapping.KeyCode == expected,
            $"{key} should map to 0x{expected:X2}, not 0x{mapping.KeyCode:X2}");
    }

    private static void AssertMedia(Ack05KeyboardKey key, int expected)
    {
        var mapping = MacKeyCodeMap.Get(key);
        Assert(
            mapping.Kind == MacKeyKind.Media && mapping.MediaKeyType == expected,
            $"{key} should map to NX key type {expected}");
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        if (!actual.SequenceEqual(expected))
        {
            throw new InvalidOperationException($"sequence mismatch: [{string.Join(", ", actual)}]");
        }
    }

    private static void AssertThrows<TException>(Action action, string message)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
