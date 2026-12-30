using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS;

namespace Ack05Enhanced.Mac;

/// <summary>
/// macOS spellings for shared keys: Control/Option/Command, Return, Delete, and
/// symbol-style compact chords (⌘⇧4) for the device map.
/// </summary>
internal static class MacNames
{
    internal static string Key(Ack05KeyboardKey key) => key switch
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
        _ => Ack05ActionFormatting.KeyDisplayName(key),
    };

    internal static string Symbol(Ack05KeyboardKey key) => key switch
    {
        Ack05KeyboardKey.LeftControl or Ack05KeyboardKey.RightControl => "⌃",
        Ack05KeyboardKey.LeftShift or Ack05KeyboardKey.RightShift => "⇧",
        Ack05KeyboardKey.LeftAlt or Ack05KeyboardKey.RightAlt => "⌥",
        Ack05KeyboardKey.LeftWindows or Ack05KeyboardKey.RightWindows => "⌘",
        >= Ack05KeyboardKey.Digit0 and <= Ack05KeyboardKey.Digit9 =>
            ((int)key - (int)Ack05KeyboardKey.Digit0).ToString(),
        Ack05KeyboardKey.Escape => "Esc",
        Ack05KeyboardKey.Tab => "⇥",
        Ack05KeyboardKey.CapsLock => "⇪",
        Ack05KeyboardKey.Backspace => "⌫",
        Ack05KeyboardKey.Delete => "⌦",
        Ack05KeyboardKey.Enter or Ack05KeyboardKey.NumpadEnter => "↩",
        Ack05KeyboardKey.ArrowUp => "↑",
        Ack05KeyboardKey.ArrowDown => "↓",
        Ack05KeyboardKey.ArrowLeft => "←",
        Ack05KeyboardKey.ArrowRight => "→",
        Ack05KeyboardKey.PageUp => "PgUp",
        Ack05KeyboardKey.PageDown => "PgDn",
        Ack05KeyboardKey.VolumeUp => "Vol+",
        Ack05KeyboardKey.VolumeDown => "Vol−",
        Ack05KeyboardKey.VolumeMute => "Mute",
        Ack05KeyboardKey.MediaPlayPause => "Play",
        Ack05KeyboardKey.MediaNext => "Next",
        Ack05KeyboardKey.MediaPrevious => "Prev",
        Ack05KeyboardKey.MediaStop => "Stop",
        Ack05KeyboardKey.Semicolon => ";",
        Ack05KeyboardKey.Equal => "=",
        Ack05KeyboardKey.Comma => ",",
        Ack05KeyboardKey.Minus => "-",
        Ack05KeyboardKey.Period => ".",
        Ack05KeyboardKey.Slash => "/",
        Ack05KeyboardKey.Backquote => "`",
        Ack05KeyboardKey.LeftBracket => "[",
        Ack05KeyboardKey.Backslash => "\\",
        Ack05KeyboardKey.RightBracket => "]",
        Ack05KeyboardKey.Quote => "'",
        _ => key.ToString(),
    };

    /// <summary>Modifiers as glued symbols, then the remaining keys: ⌘⇧4, ⌃Space, Vol+.</summary>
    internal static string CompactChord(IReadOnlyList<Ack05KeyboardKey> keys)
    {
        var modifiers = string.Concat(keys.Where(Ack05ActionFormatting.IsModifier).Select(Symbol));
        var rest = string.Join("+", keys.Where(key => !Ack05ActionFormatting.IsModifier(key)).Select(Symbol));
        return modifiers + rest;
    }

    internal static string FullChord(IReadOnlyList<Ack05KeyboardKey> keys) =>
        string.Join(" + ", keys.Select(Key));

    internal static string Compact(Ack05Action action, Ack05Profile? profile = null) =>
        Ack05ActionFormatting.CompactAction(action, profile, CompactChord);

    internal static string Full(Ack05Action action, Ack05Profile? profile = null) =>
        Ack05ActionFormatting.FullAction(action, profile, FullChord);

    internal static string PaletteTitle(Ack05PaletteEntry entry) =>
        entry.Key is { } key ? Key(key) : entry.Title;

    internal static string PaletteSubtitle(Ack05PaletteEntry entry) =>
        entry.Key is { } key && !MacKeyCodeMap.IsSupported(key) ? "Not on macOS" : entry.Subtitle;

    /// <summary>
    /// Searches the shared catalog by its own names and by the macOS names shown on cards.
    /// </summary>
    internal static IReadOnlyList<Ack05PaletteEntry> Search(string query)
    {
        var trimmed = query.Trim();
        return Ack05ActionCatalog.Categories
            .SelectMany(Ack05ActionCatalog.EntriesFor)
            .DistinctBy(entry => (entry.Key, entry.Kind))
            .Where(entry =>
                entry.Title.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                entry.Subtitle.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                PaletteTitle(entry).Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }
}
