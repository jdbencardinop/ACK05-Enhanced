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
