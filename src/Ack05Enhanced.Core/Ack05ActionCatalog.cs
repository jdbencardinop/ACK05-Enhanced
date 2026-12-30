namespace Ack05Enhanced.Core;

/// <summary>
/// Where the action being edited will run. Some actions are invalid in some places.
/// </summary>
public enum Ack05ActionUsage
{
    Binding,
    Tap,
    Hold,
    Combo,
    Radial,
}

/// <summary>
/// One action-palette card. Keyboard entries set <see cref="Key"/>; exclusive entries set <see cref="Kind"/>.
/// </summary>
public sealed record Ack05PaletteEntry(
    Ack05KeyboardKey? Key,
    Ack05ActionKind? Kind,
    string Title,
    string Subtitle)
{
    public static Ack05PaletteEntry Keyboard(
        Ack05KeyboardKey key,
        string title,
        string subtitle) => new(key, null, title, subtitle);

    public static Ack05PaletteEntry Exclusive(
        Ack05ActionKind kind,
        string title,
        string subtitle) => new(null, kind, title, subtitle);
}

/// <summary>
/// The action library shown by every editor front end.
/// </summary>
public static class Ack05ActionCatalog
{
    public const string CommonCategory = "Common";
    public const string TargetsCategory = "Targets";
    public const string LayersCategory = "Layers";
    public const string NavigationCategory = "Navigation";
    public const string NormalKeysCategory = "Normal Keys";
    public const string ModifiersCategory = "Modifiers";
    public const string FunctionKeysCategory = "Function Keys";
    public const string NumpadCategory = "Numpad";
    public const string MediaCategory = "Media";
    public const string OtherKeysCategory = "Other Keys";

    private static readonly Dictionary<string, Ack05PaletteEntry[]> Entries = BuildEntries();

    public static IReadOnlyList<string> Categories { get; } =
    [
        CommonCategory,
        TargetsCategory,
        LayersCategory,
        NavigationCategory,
        NormalKeysCategory,
        ModifiersCategory,
        FunctionKeysCategory,
        NumpadCategory,
        MediaCategory,
        OtherKeysCategory,
    ];

    public static IReadOnlyList<Ack05PaletteEntry> EntriesFor(string category) =>
        Entries.TryGetValue(category, out var entries) ? entries : Entries[CommonCategory];

    /// <summary>
    /// Case-insensitive title/subtitle search across every category, without duplicates.
    /// </summary>
    public static IReadOnlyList<Ack05PaletteEntry> Search(string query, bool includeMacNames = false)
    {
        var trimmed = query.Trim();
        return Categories
            .SelectMany(category => Entries[category])
            .DistinctBy(entry => (entry.Key, entry.Kind))
            .Where(entry => entry.Title.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                            entry.Subtitle.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                            (includeMacNames && entry.Key is { } key &&
                             Ack05ActionFormatting.MacKeyDisplayName(key).Contains(trimmed, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    public static string CategoryOf(Ack05KeyboardKey key)
    {
        if (Ack05ActionFormatting.IsModifier(key))
        {
            return ModifiersCategory;
        }

        if (IsRange(key, Ack05KeyboardKey.F1, Ack05KeyboardKey.F24))
        {
            return FunctionKeysCategory;
        }

        if (IsRange(key, Ack05KeyboardKey.Numpad0, Ack05KeyboardKey.NumpadEnter) ||
            key == Ack05KeyboardKey.NumLock)
        {
            return NumpadCategory;
        }

        if (IsRange(key, Ack05KeyboardKey.VolumeMute, Ack05KeyboardKey.MediaPlayPause))
        {
            return MediaCategory;
        }

        if (key is Ack05KeyboardKey.Insert or Ack05KeyboardKey.Delete or
            Ack05KeyboardKey.Home or Ack05KeyboardKey.End or
            Ack05KeyboardKey.PageUp or Ack05KeyboardKey.PageDown or
            Ack05KeyboardKey.ArrowUp or Ack05KeyboardKey.ArrowDown or
            Ack05KeyboardKey.ArrowLeft or Ack05KeyboardKey.ArrowRight)
        {
            return NavigationCategory;
        }

        if (key is Ack05KeyboardKey.CapsLock or Ack05KeyboardKey.PrintScreen or
            Ack05KeyboardKey.ScrollLock or Ack05KeyboardKey.Pause or Ack05KeyboardKey.Menu)
        {
            return OtherKeysCategory;
        }

        return NormalKeysCategory;
    }

    /// <summary>
    /// The category a palette should show for an existing action.
    /// </summary>
    public static string CategoryFor(Ack05Action action)
    {
        if (action.Kind is Ack05ActionKind.MomentaryLayer or
            Ack05ActionKind.ToggleLayer or Ack05ActionKind.TapToggleHoldLayer)
        {
            return LayersCategory;
        }

        if (action.Kind == Ack05ActionKind.OpenTarget)
        {
            return TargetsCategory;
        }

        if (action.Kind == Ack05ActionKind.KeyboardChord && action.Keys?.FirstOrDefault() is { } key)
        {
            return CategoryOf(key);
        }

        return CommonCategory;
    }

    /// <summary>
    /// True when an exclusive action kind cannot be used for the given usage.
    /// Pulse-only controls (roller rotation) cannot hold layers.
    /// </summary>
    public static bool IsBlocked(Ack05ActionKind? kind, Ack05ActionUsage usage, bool pulseOnly)
    {
        if (kind?.IsPortable() == true)
        {
            return usage != Ack05ActionUsage.Binding;
        }

        if (pulseOnly && kind is Ack05ActionKind.MomentaryLayer or
            Ack05ActionKind.TapToggleHoldLayer)
        {
            return true;
        }

        return usage switch
        {
            Ack05ActionUsage.Tap => kind is Ack05ActionKind.Transparent or
                Ack05ActionKind.MomentaryLayer or Ack05ActionKind.TapToggleHoldLayer,
            Ack05ActionUsage.Hold => kind is Ack05ActionKind.Transparent or
                Ack05ActionKind.MouseWheel or Ack05ActionKind.ToggleLayer or
                Ack05ActionKind.TapToggleHoldLayer or Ack05ActionKind.OpenTarget,
            Ack05ActionUsage.Combo => kind is Ack05ActionKind.Transparent or
                Ack05ActionKind.TapToggleHoldLayer,
            Ack05ActionUsage.Radial => kind is Ack05ActionKind.Transparent or
                Ack05ActionKind.MomentaryLayer or Ack05ActionKind.TapToggleHoldLayer,
            _ => false,
        };
    }

    private static Dictionary<string, Ack05PaletteEntry[]> BuildEntries()
    {
        var entries = new Dictionary<string, List<Ack05PaletteEntry>>(StringComparer.Ordinal)
        {
            [CommonCategory] = [],
            [TargetsCategory] = [],
            [LayersCategory] = [],
            [NavigationCategory] = [],
            [NormalKeysCategory] = [],
            [ModifiersCategory] = [],
            [FunctionKeysCategory] = [],
            [NumpadCategory] = [],
            [MediaCategory] = [],
            [OtherKeysCategory] = [],
        };

        var common = entries[CommonCategory];
        common.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.Disabled, "Disabled", "No output"));
        common.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.Transparent, "Transparent", "Fall through"));
        foreach (var kind in Enum.GetValues<Ack05ActionKind>().Where(kind => kind.IsPortable()))
        {
            common.Add(Ack05PaletteEntry.Exclusive(kind, kind.ToString(), "Ctrl / Cmd"));
        }
        foreach (var key in new[]
                 {
                     Ack05KeyboardKey.Escape,
                     Ack05KeyboardKey.Enter,
                     Ack05KeyboardKey.Space,
                     Ack05KeyboardKey.Backspace,
                     Ack05KeyboardKey.Tab,
                 })
        {
            common.Add(KeyboardEntry(key));
        }

        common.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.MomentaryLayer, "MO", "Hold layer"));
        common.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.ToggleLayer, "Toggle", "Latch layer"));
        common.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.MouseWheel, "Mouse Wheel", "Pulse"));
        common.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.OpenTarget, "Open Target", "App, file, folder, or URL"));

        entries[TargetsCategory].Add(Ack05PaletteEntry.Exclusive(
            Ack05ActionKind.OpenTarget,
            "Open Target",
            "App, file, folder, or URL"));

        foreach (var key in Enum.GetValues<Ack05KeyboardKey>())
        {
            entries[CategoryOf(key)].Add(KeyboardEntry(key));
        }

        var layers = entries[LayersCategory];
        layers.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.MomentaryLayer, "Momentary (MO)", "Active while held"));
        layers.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.ToggleLayer, "Toggle (TG)", "Press to latch"));
        layers.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.TapToggleHoldLayer, "Tap / Hold", "Tap toggles, hold shifts"));
        layers.Add(Ack05PaletteEntry.Exclusive(Ack05ActionKind.Transparent, "Transparent", "Use lower layer"));

        return entries.ToDictionary(
            pair => pair.Key,
            pair => pair.Value.ToArray(),
            StringComparer.Ordinal);
    }

    private static Ack05PaletteEntry KeyboardEntry(Ack05KeyboardKey key) =>
        Ack05PaletteEntry.Keyboard(key, Ack05ActionFormatting.KeyDisplayName(key), "Keyboard");

    private static bool IsRange(Ack05KeyboardKey key, Ack05KeyboardKey first, Ack05KeyboardKey last) =>
        (int)key >= (int)first && (int)key <= (int)last;
}
