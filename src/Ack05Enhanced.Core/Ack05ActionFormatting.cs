namespace Ack05Enhanced.Core;

/// <summary>
/// Shared, platform-neutral labels for actions, controls and keys.
/// </summary>
public static class Ack05ActionFormatting
{
    public static string DescribeAction(Ack05Action action) =>
        action.Kind switch
        {
            Ack05ActionKind.Disabled => "Disabled",
            Ack05ActionKind.Transparent => "Transparent",
            Ack05ActionKind.KeyboardChord => string.Join(" + ", action.Keys ?? []),
            Ack05ActionKind.MouseWheel => $"Wheel {action.WheelSteps:+#;-#;0}",
            Ack05ActionKind.OpenTarget => $"Open {CompactTarget(action.Target)}",
            Ack05ActionKind.MomentaryLayer => $"MO({action.TargetLayer})",
            Ack05ActionKind.ToggleLayer => $"TG({action.TargetLayer})",
            Ack05ActionKind.TapToggleHoldLayer => $"Tap/Hold({action.TargetLayer})",
            Ack05ActionKind.TapHold => $"TH({action.TapHoldId})",
            _ => action.Kind.ToString(),
        };

    /// <summary>
    /// Short label for a device-map key (at most 11 characters). <paramref name="chord"/>
    /// lets a host render keyboard chords with platform key names.
    /// </summary>
    public static string CompactAction(
        Ack05Action action,
        Ack05Profile? profile = null,
        Func<IReadOnlyList<Ack05KeyboardKey>, string>? chord = null)
    {
        var value = action.Kind switch
        {
            Ack05ActionKind.Disabled => "—",
            Ack05ActionKind.Transparent => "TRNS",
            Ack05ActionKind.KeyboardChord => (chord ?? JoinCompact)(action.Keys ?? []),
            Ack05ActionKind.MouseWheel => $"Wheel {action.WheelSteps:+#;-#;0}",
            Ack05ActionKind.OpenTarget => "OPEN",
            Ack05ActionKind.MomentaryLayer => $"MO({action.TargetLayer})",
            Ack05ActionKind.ToggleLayer => $"TG({action.TargetLayer})",
            Ack05ActionKind.TapToggleHoldLayer => $"T/H({action.TargetLayer})",
            Ack05ActionKind.TapHold => CompactTapHold(action, profile, chord),
            _ => action.Kind.ToString(),
        };
        return value.Length <= 11 ? value : value[..10] + "…";
    }

    /// <summary>
    /// Full one-line description for tooltips and accessibility.
    /// </summary>
    public static string FullAction(
        Ack05Action action,
        Ack05Profile? profile = null,
        Func<IReadOnlyList<Ack05KeyboardKey>, string>? chord = null) =>
        action.Kind switch
        {
            Ack05ActionKind.Disabled => "Disabled",
            Ack05ActionKind.Transparent => "Transparent (fall through)",
            Ack05ActionKind.KeyboardChord => (chord ?? JoinFull)(action.Keys ?? []),
            Ack05ActionKind.MouseWheel => $"Mouse wheel {action.WheelSteps:+#;-#;0}",
            Ack05ActionKind.OpenTarget => $"Open {action.Target}",
            Ack05ActionKind.MomentaryLayer => $"Momentary Layer {action.TargetLayer}",
            Ack05ActionKind.ToggleLayer => $"Toggle Layer {action.TargetLayer}",
            Ack05ActionKind.TapToggleHoldLayer => $"Tap Toggle / Hold Layer {action.TargetLayer}",
            Ack05ActionKind.TapHold => FullTapHold(action, profile, chord),
            _ => action.Kind.ToString(),
        };

    public static string CompactKeyboardKey(Ack05KeyboardKey key) => key switch
    {
        Ack05KeyboardKey.Backspace => "Bksp",
        Ack05KeyboardKey.Escape => "Esc",
        Ack05KeyboardKey.LeftControl => "LCtrl",
        Ack05KeyboardKey.RightControl => "RCtrl",
        Ack05KeyboardKey.LeftShift => "LShift",
        Ack05KeyboardKey.RightShift => "RShift",
        Ack05KeyboardKey.LeftAlt => "LAlt",
        Ack05KeyboardKey.RightAlt => "RAlt",
        Ack05KeyboardKey.LeftWindows => "LWin",
        Ack05KeyboardKey.RightWindows => "RWin",
        Ack05KeyboardKey.VolumeMute => "Mute",
        Ack05KeyboardKey.VolumeUp => "Vol+",
        Ack05KeyboardKey.VolumeDown => "Vol-",
        Ack05KeyboardKey.MediaPlayPause => "Play",
        Ack05KeyboardKey.MediaPrevious => "Prev",
        Ack05KeyboardKey.MediaNext => "Next",
        Ack05KeyboardKey.MediaStop => "Stop",
        Ack05KeyboardKey.ArrowUp => "Up",
        Ack05KeyboardKey.ArrowDown => "Down",
        Ack05KeyboardKey.ArrowLeft => "Left",
        Ack05KeyboardKey.ArrowRight => "Right",
        _ => key.ToString(),
    };

    private static string JoinCompact(IReadOnlyList<Ack05KeyboardKey> keys) => string.Join("+", keys);

    private static string JoinFull(IReadOnlyList<Ack05KeyboardKey> keys) => string.Join(" + ", keys);

    private static Ack05TapHoldDefinition? FindTapHold(Ack05Action action, Ack05Profile? profile) =>
        profile?.TapHolds.FirstOrDefault(item => string.Equals(
            item.Id,
            action.TapHoldId,
            StringComparison.OrdinalIgnoreCase));

    private static string CompactTapHold(
        Ack05Action action,
        Ack05Profile? profile,
        Func<IReadOnlyList<Ack05KeyboardKey>, string>? chord) =>
        FindTapHold(action, profile) is { } definition
            ? $"{CompactTapHoldSlot(definition.OnTap, chord)}/{CompactTapHoldSlot(definition.OnHold, chord)}"
            : $"TH({action.TapHoldId})";

    private static string CompactTapHoldSlot(
        Ack05Action action,
        Func<IReadOnlyList<Ack05KeyboardKey>, string>? chord) => action.Kind switch
    {
        Ack05ActionKind.Disabled => "—",
        Ack05ActionKind.KeyboardChord => chord?.Invoke(action.Keys ?? []) ??
            string.Join("+", (action.Keys ?? []).Select(CompactKeyboardKey)),
        Ack05ActionKind.MouseWheel => $"Wh{action.WheelSteps:+#;-#;0}",
        Ack05ActionKind.OpenTarget => "Open",
        Ack05ActionKind.MomentaryLayer => $"MO({action.TargetLayer})",
        Ack05ActionKind.ToggleLayer => $"TG({action.TargetLayer})",
        _ => CompactAction(action, chord: chord),
    };

    private static string FullTapHold(
        Ack05Action action,
        Ack05Profile? profile,
        Func<IReadOnlyList<Ack05KeyboardKey>, string>? chord) =>
        FindTapHold(action, profile) is { } definition
            ? $"Tap & Hold {definition.Id}: Tap {FullAction(definition.OnTap, chord: chord)} / Hold {FullAction(definition.OnHold, chord: chord)}"
            : $"Tap & Hold {action.TapHoldId}";

    public static string CompactTarget(string? target)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return "target";
        }

        if (Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return uri.Host.Length > 0 ? uri.Host : target;
        }

        var trimmed = target.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return Path.GetFileName(trimmed) is { Length: > 0 } name ? name : target;
    }

    public static string ControlDisplayName(Ack05Control control) => control switch
    {
        Ack05Control.RollerClockwise => "Roller CW",
        Ack05Control.RollerCounterClockwise => "Roller CCW",
        Ack05Control.RollerPress => "Roller Press",
        _ => control.ToString(),
    };

    public static string MacKeyDisplayName(Ack05KeyboardKey key) => key switch
    {
        Ack05KeyboardKey.LeftControl => "Left Control",
        Ack05KeyboardKey.RightControl => "Right Control",
        Ack05KeyboardKey.LeftAlt => "Left Option",
        Ack05KeyboardKey.RightAlt => "Right Option",
        Ack05KeyboardKey.LeftWindows => "Left Command",
        Ack05KeyboardKey.RightWindows => "Right Command",
        Ack05KeyboardKey.Backspace => "Delete",
        Ack05KeyboardKey.Delete => "Forward Delete",
        Ack05KeyboardKey.Enter => "Return",
        Ack05KeyboardKey.Insert => "Help / Insert",
        Ack05KeyboardKey.PrintScreen => "Print Screen (F13)",
        Ack05KeyboardKey.ScrollLock => "Scroll Lock (F14)",
        Ack05KeyboardKey.Pause => "Pause (F15)",
        _ => KeyDisplayName(key),
    };

    public static string PlatformChord(IReadOnlyList<Ack05KeyboardKey> keys, Ack05Scope scope) =>
        string.Join(" + ", OrderChordKeys(keys).Select(key => scope == Ack05Scope.MacOS
            ? MacKeyDisplayName(key) : KeyDisplayName(key)));

    public static string PlatformCompactChord(IReadOnlyList<Ack05KeyboardKey> keys, Ack05Scope scope) =>
        string.Join("+", OrderChordKeys(keys).Select(key => (scope, key) switch
        {
            (Ack05Scope.MacOS, Ack05KeyboardKey.LeftWindows or Ack05KeyboardKey.RightWindows) => "Cmd",
            (Ack05Scope.MacOS, Ack05KeyboardKey.LeftAlt or Ack05KeyboardKey.RightAlt) => "Opt",
            _ => CompactKeyboardKey(key),
        }));

    public static string KeyDisplayName(Ack05KeyboardKey key) => key switch
    {
        >= Ack05KeyboardKey.Digit0 and <= Ack05KeyboardKey.Digit9 =>
            ((int)key - (int)Ack05KeyboardKey.Digit0).ToString(),
        Ack05KeyboardKey.LeftControl => "Left Ctrl",
        Ack05KeyboardKey.RightControl => "Right Ctrl",
        Ack05KeyboardKey.LeftShift => "Left Shift",
        Ack05KeyboardKey.RightShift => "Right Shift",
        Ack05KeyboardKey.LeftAlt => "Left Alt",
        Ack05KeyboardKey.RightAlt => "Right Alt",
        Ack05KeyboardKey.LeftWindows => "Left Windows",
        Ack05KeyboardKey.RightWindows => "Right Windows",
        Ack05KeyboardKey.ArrowUp => "Up Arrow",
        Ack05KeyboardKey.ArrowDown => "Down Arrow",
        Ack05KeyboardKey.ArrowLeft => "Left Arrow",
        Ack05KeyboardKey.ArrowRight => "Right Arrow",
        Ack05KeyboardKey.PageUp => "Page Up",
        Ack05KeyboardKey.PageDown => "Page Down",
        Ack05KeyboardKey.PrintScreen => "Print Screen",
        Ack05KeyboardKey.ScrollLock => "Scroll Lock",
        Ack05KeyboardKey.NumLock => "Num Lock",
        Ack05KeyboardKey.NumpadAdd => "Numpad +",
        Ack05KeyboardKey.NumpadSubtract => "Numpad -",
        Ack05KeyboardKey.NumpadMultiply => "Numpad *",
        Ack05KeyboardKey.NumpadDivide => "Numpad /",
        Ack05KeyboardKey.NumpadDecimal => "Numpad .",
        Ack05KeyboardKey.NumpadEnter => "Numpad Enter",
        Ack05KeyboardKey.VolumeMute => "Mute",
        Ack05KeyboardKey.VolumeDown => "Volume Down",
        Ack05KeyboardKey.VolumeUp => "Volume Up",
        Ack05KeyboardKey.MediaNext => "Next Track",
        Ack05KeyboardKey.MediaPrevious => "Previous Track",
        Ack05KeyboardKey.MediaStop => "Stop Media",
        Ack05KeyboardKey.MediaPlayPause => "Play / Pause",
        _ => key.ToString(),
    };

    public static bool IsModifier(Ack05KeyboardKey key) =>
        key is Ack05KeyboardKey.LeftControl or Ack05KeyboardKey.RightControl or
            Ack05KeyboardKey.LeftShift or Ack05KeyboardKey.RightShift or
            Ack05KeyboardKey.LeftAlt or Ack05KeyboardKey.RightAlt or
            Ack05KeyboardKey.LeftWindows or Ack05KeyboardKey.RightWindows;

    /// <summary>
    /// Orders a chord so modifiers are pressed first, keeping the relative order otherwise.
    /// </summary>
    public static Ack05KeyboardKey[] OrderChordKeys(IEnumerable<Ack05KeyboardKey> keys) =>
        keys.OrderBy(key => IsModifier(key) ? 0 : 1).ToArray();
}
