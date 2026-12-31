using Ack05Enhanced.Core;

namespace Ack05Enhanced.MacOS;

/// <summary>
/// Tracks synthetic modifiers so every posted CGEvent carries consistent flags.
/// macOS derives shortcut modifiers from each event's flags rather than from
/// previously posted modifier key-downs.
/// </summary>
internal sealed class MacModifierState
{
    private readonly HashSet<Ack05KeyboardKey> _held = new();

    internal ulong SyntheticFlags { get; private set; }

    internal void Apply(Ack05KeyboardKey key, bool down)
    {
        var mapping = MacKeyCodeMap.Get(key);
        if (mapping.Kind != MacKeyKind.Modifier)
        {
            throw new ArgumentException($"{key} is not a modifier.", nameof(key));
        }

        if (down)
        {
            _held.Add(key);
        }
        else
        {
            _held.Remove(key);
        }

        SyntheticFlags = 0;
        foreach (var held in _held)
        {
            SyntheticFlags |= MacKeyCodeMap.Get(held).Flags;
        }
    }

    /// <summary>
    /// Combines physical hardware modifiers with synthetic ones, then adds the
    /// per-key attributes macOS sets for arrows, function, and keypad keys.
    /// </summary>
    internal ulong Compose(ulong hardwareFlags, ulong keyFlags = 0) =>
        (hardwareFlags & MacKeyCodeMap.ModifierMask) |
        SyntheticFlags |
        keyFlags |
        MacKeyCodeMap.FlagNonCoalesced;
}
