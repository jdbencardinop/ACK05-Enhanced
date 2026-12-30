using System.Text.Json;
using Ack05Enhanced.Core;

namespace Ack05Enhanced.MacOS;

public enum MacKeyKind
{
    Unsupported,
    Key,
    Modifier,
    Media,
}

/// <summary>
/// How one platform-neutral key is produced on macOS: a Carbon virtual key code
/// (layout-position based), a modifier with its event flag bits, or an
/// NX system-defined media key.
/// </summary>
public readonly record struct MacKeyMapping(
    MacKeyKind Kind,
    ushort KeyCode = 0,
    ulong Flags = 0,
    int MediaKeyType = -1);

public static class MacKeyCodeMap
{
    // CGEventFlags device-independent masks.
    internal const ulong FlagAlphaShift = 0x0001_0000;
    internal const ulong FlagShift = 0x0002_0000;
    internal const ulong FlagControl = 0x0004_0000;
    internal const ulong FlagAlternate = 0x0008_0000;
    internal const ulong FlagCommand = 0x0010_0000;
    internal const ulong FlagNumericPad = 0x0020_0000;
    internal const ulong FlagSecondaryFn = 0x0080_0000;
    internal const ulong FlagNonCoalesced = 0x0000_0100;

    // IOLLEvent.h device-dependent (left/right) masks.
    internal const ulong DeviceLeftControl = 0x0000_0001;
    internal const ulong DeviceLeftShift = 0x0000_0002;
    internal const ulong DeviceRightShift = 0x0000_0004;
    internal const ulong DeviceLeftCommand = 0x0000_0008;
    internal const ulong DeviceRightCommand = 0x0000_0010;
    internal const ulong DeviceLeftAlternate = 0x0000_0020;
    internal const ulong DeviceRightAlternate = 0x0000_0040;
    internal const ulong DeviceRightControl = 0x0000_2000;

    internal const ulong ModifierMask =
        FlagAlphaShift | FlagShift | FlagControl | FlagAlternate | FlagCommand |
        DeviceLeftControl | DeviceLeftShift | DeviceRightShift | DeviceLeftCommand |
        DeviceRightCommand | DeviceLeftAlternate | DeviceRightAlternate | DeviceRightControl;

    // NX_KEYTYPE_* values from IOKit/hidsystem/ev_keymap.h.
    internal const int MediaSoundUp = 0;
    internal const int MediaSoundDown = 1;
    internal const int MediaMute = 7;
    internal const int MediaPlay = 16;
    internal const int MediaNext = 17;
    internal const int MediaPrevious = 18;

    private const ulong Fn = FlagSecondaryFn;
    private const ulong Arrow = FlagSecondaryFn | FlagNumericPad;
    private const ulong Pad = FlagNumericPad;

    private static readonly ushort[] LetterCodes =
    [
        0x00, 0x0B, 0x08, 0x02, 0x0E, 0x03, 0x05, 0x04, 0x22, 0x26, 0x28, 0x25, 0x2E,
        0x2D, 0x1F, 0x23, 0x0C, 0x0F, 0x01, 0x11, 0x20, 0x09, 0x0D, 0x07, 0x10, 0x06,
    ];

    private static readonly ushort[] DigitCodes =
        [0x1D, 0x12, 0x13, 0x14, 0x15, 0x17, 0x16, 0x1A, 0x1C, 0x19];

    // F1-F20; macOS has no virtual key codes for F21-F24.
    private static readonly ushort[] FunctionCodes =
    [
        0x7A, 0x78, 0x63, 0x76, 0x60, 0x61, 0x62, 0x64, 0x65, 0x6D,
        0x67, 0x6F, 0x69, 0x6B, 0x71, 0x6A, 0x40, 0x4F, 0x50, 0x5A,
    ];

    private static readonly ushort[] NumpadDigitCodes =
        [0x52, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5B, 0x5C];

    public static MacKeyMapping Get(Ack05KeyboardKey key) => key switch
    {
        >= Ack05KeyboardKey.A and <= Ack05KeyboardKey.Z =>
            Key(LetterCodes[key - Ack05KeyboardKey.A]),
        >= Ack05KeyboardKey.Digit0 and <= Ack05KeyboardKey.Digit9 =>
            Key(DigitCodes[key - Ack05KeyboardKey.Digit0]),
        >= Ack05KeyboardKey.F1 and <= Ack05KeyboardKey.F20 =>
            Key(FunctionCodes[key - Ack05KeyboardKey.F1], Fn),
        >= Ack05KeyboardKey.F21 and <= Ack05KeyboardKey.F24 => Unsupported,
        Ack05KeyboardKey.Escape => Key(0x35),
        Ack05KeyboardKey.Tab => Key(0x30),
        Ack05KeyboardKey.CapsLock => Key(0x39),
        Ack05KeyboardKey.Backspace => Key(0x33),
        Ack05KeyboardKey.Enter => Key(0x24),
        Ack05KeyboardKey.Space => Key(0x31),
        // PC keys follow Apple's USB HID translation: Insert -> Help,
        // PrintScreen/ScrollLock/Pause -> F13/F14/F15, NumLock -> Clear.
        Ack05KeyboardKey.Insert => Key(0x72, Fn),
        Ack05KeyboardKey.Delete => Key(0x75, Fn),
        Ack05KeyboardKey.Home => Key(0x73, Fn),
        Ack05KeyboardKey.End => Key(0x77, Fn),
        Ack05KeyboardKey.PageUp => Key(0x74, Fn),
        Ack05KeyboardKey.PageDown => Key(0x79, Fn),
        Ack05KeyboardKey.ArrowUp => Key(0x7E, Arrow),
        Ack05KeyboardKey.ArrowDown => Key(0x7D, Arrow),
        Ack05KeyboardKey.ArrowLeft => Key(0x7B, Arrow),
        Ack05KeyboardKey.ArrowRight => Key(0x7C, Arrow),
        Ack05KeyboardKey.PrintScreen => Key(0x69, Fn),
        Ack05KeyboardKey.ScrollLock => Key(0x6B, Fn),
        Ack05KeyboardKey.Pause => Key(0x71, Fn),
        Ack05KeyboardKey.LeftControl => Modifier(0x3B, FlagControl | DeviceLeftControl),
        Ack05KeyboardKey.RightControl => Modifier(0x3E, FlagControl | DeviceRightControl),
        Ack05KeyboardKey.LeftShift => Modifier(0x38, FlagShift | DeviceLeftShift),
        Ack05KeyboardKey.RightShift => Modifier(0x3C, FlagShift | DeviceRightShift),
        Ack05KeyboardKey.LeftAlt => Modifier(0x3A, FlagAlternate | DeviceLeftAlternate),
        Ack05KeyboardKey.RightAlt => Modifier(0x3D, FlagAlternate | DeviceRightAlternate),
        Ack05KeyboardKey.LeftWindows => Modifier(0x37, FlagCommand | DeviceLeftCommand),
        Ack05KeyboardKey.RightWindows => Modifier(0x36, FlagCommand | DeviceRightCommand),
        Ack05KeyboardKey.Menu => Key(0x6E),
        Ack05KeyboardKey.NumLock => Key(0x47, Pad),
        >= Ack05KeyboardKey.Numpad0 and <= Ack05KeyboardKey.Numpad9 =>
            Key(NumpadDigitCodes[key - Ack05KeyboardKey.Numpad0], Pad),
        Ack05KeyboardKey.NumpadAdd => Key(0x45, Pad),
        Ack05KeyboardKey.NumpadSubtract => Key(0x4E, Pad),
        Ack05KeyboardKey.NumpadMultiply => Key(0x43, Pad),
        Ack05KeyboardKey.NumpadDivide => Key(0x4B, Pad),
        Ack05KeyboardKey.NumpadDecimal => Key(0x41, Pad),
        Ack05KeyboardKey.NumpadEnter => Key(0x4C, Pad),
        Ack05KeyboardKey.Semicolon => Key(0x29),
        Ack05KeyboardKey.Equal => Key(0x18),
        Ack05KeyboardKey.Comma => Key(0x2B),
        Ack05KeyboardKey.Minus => Key(0x1B),
        Ack05KeyboardKey.Period => Key(0x2F),
        Ack05KeyboardKey.Slash => Key(0x2C),
        Ack05KeyboardKey.Backquote => Key(0x32),
        Ack05KeyboardKey.LeftBracket => Key(0x21),
        Ack05KeyboardKey.Backslash => Key(0x2A),
        Ack05KeyboardKey.RightBracket => Key(0x1E),
        Ack05KeyboardKey.Quote => Key(0x27),
        Ack05KeyboardKey.VolumeMute => Media(MediaMute),
        Ack05KeyboardKey.VolumeDown => Media(MediaSoundDown),
        Ack05KeyboardKey.VolumeUp => Media(MediaSoundUp),
        Ack05KeyboardKey.MediaNext => Media(MediaNext),
        Ack05KeyboardKey.MediaPrevious => Media(MediaPrevious),
        Ack05KeyboardKey.MediaPlayPause => Media(MediaPlay),
        // macOS has no system-defined Stop media key.
        Ack05KeyboardKey.MediaStop => Unsupported,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown keyboard key."),
    };

    public static bool IsSupported(Ack05KeyboardKey key) =>
        Get(key).Kind != MacKeyKind.Unsupported;

    /// <summary>
    /// Maps a physical macOS virtual key code back to its platform-neutral key, for shortcut
    /// capture. When several keys share a code (PrintScreen/F13), the earlier enum value wins.
    /// </summary>
    public static bool TryGetKey(ushort keyCode, out Ack05KeyboardKey key) =>
        KeysByCode.TryGetValue(keyCode, out key);

    private static readonly Dictionary<ushort, Ack05KeyboardKey> KeysByCode = BuildKeysByCode();

    private static Dictionary<ushort, Ack05KeyboardKey> BuildKeysByCode()
    {
        var keys = new Dictionary<ushort, Ack05KeyboardKey>();
        foreach (var key in Enum.GetValues<Ack05KeyboardKey>())
        {
            var mapping = Get(key);
            if (mapping.Kind is MacKeyKind.Key or MacKeyKind.Modifier)
            {
                keys.TryAdd(mapping.KeyCode, key);
            }
        }

        return keys;
    }

    /// <summary>
    /// Lists keyboard keys used anywhere in the configuration that macOS cannot
    /// produce. Output skips them silently, so hosts should surface this list.
    /// </summary>
    public static IReadOnlyList<Ack05KeyboardKey> FindUnsupportedKeys(Ack05Configuration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        using var document = JsonDocument.Parse(Ack05ConfigurationJson.Serialize(configuration));
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectKeyNames(document.RootElement, used);
        return Enum.GetValues<Ack05KeyboardKey>()
            .Where(key => !IsSupported(key) && used.Contains(key.ToString()))
            .ToArray();
    }

    private static void CollectKeyNames(JsonElement element, HashSet<string> keys)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (property.NameEquals("keys") &&
                        property.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in property.Value.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.String &&
                                item.GetString() is { } name)
                            {
                                keys.Add(name);
                            }
                        }
                    }
                    else
                    {
                        CollectKeyNames(property.Value, keys);
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    CollectKeyNames(item, keys);
                }

                break;
        }
    }

    private static MacKeyMapping Unsupported => new(MacKeyKind.Unsupported);

    private static MacKeyMapping Key(ushort code, ulong flags = 0) =>
        new(MacKeyKind.Key, code, flags);

    private static MacKeyMapping Modifier(ushort code, ulong flags) =>
        new(MacKeyKind.Modifier, code, flags);

    private static MacKeyMapping Media(int type) =>
        new(MacKeyKind.Media, MediaKeyType: type);
}
