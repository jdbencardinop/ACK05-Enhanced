using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS;
using AppKit;
using CoreGraphics;
using Foundation;

namespace Ack05Enhanced.Mac.Views;

/// <summary>
/// Small document-modal sheets. Each sheet calls its completion exactly once.
/// </summary>
internal static class Sheets
{
    /// <summary>Asks for an app, file, folder, or HTTP(S) URL. Completes with null on cancel.</summary>
    internal static void ChooseOpenTarget(NSWindow parent, string? initialTarget, Action<string?> completion)
    {
        var panel = CreatePanel("Open Target", 620, 220);
        var content = new FlippedLayout(panel.ContentView!.Bounds.Size);
        var field = new NSTextField
        {
            StringValue = initialTarget ?? string.Empty,
            PlaceholderString = "/Applications/Music.app  or  https://example.com",
            Font = Theme.Body,
        };
        Theme.SetAccessibilityLabel(field, "Target path or URL");
        var error = Theme.Label(string.Empty, Theme.Mono(11), Theme.LiveError);
        var done = false;

        void Finish(string? target)
        {
            if (done)
            {
                return;
            }

            done = true;
            parent.EndSheet(panel);
            panel.OrderOut(null);
            completion(target);
        }

        void Accept()
        {
            var target = field.StringValue.Trim();
            if (target.Length is 0 or > 2048 || !Ack05ConfigurationValidator.IsSupportedOpenTarget(target))
            {
                error.StringValue = "Enter an absolute file or folder path, or an absolute HTTP/HTTPS URL.";
                panel.MakeFirstResponder(field);
                return;
            }

            Finish(target);
        }

        void Browse(bool folders)
        {
            var open = NSOpenPanel.OpenPanel;
            open.CanChooseFiles = !folders;
            open.CanChooseDirectories = folders;
            open.TreatsFilePackagesAsDirectories = false;
            open.AllowsMultipleSelection = false;
            open.Title = folders ? "Choose a folder to open" : "Choose an app or file to open";
            open.BeginSheet(panel, result =>
            {
                if (result == (nint)(long)NSModalResponse.OK && open.Url?.Path is { } path)
                {
                    field.StringValue = path;
                    error.StringValue = string.Empty;
                }
            });
        }

        var cancel = Theme.Button("Cancel", () => Finish(null));
        cancel.KeyEquivalent = "\u001b";
        var use = Theme.Button("Use Target", Accept);
        use.KeyEquivalent = "\r";
        content.Add(Theme.Label("App, file, folder, or HTTP/HTTPS URL", Theme.Mono(12), Theme.Ink), 20, 18, 580, 18);
        content.Add(field, 20, 44, 336, 24);
        content.Add(Theme.Button("Choose File…", () => Browse(folders: false)), 364, 42, 116, 28);
        content.Add(Theme.Button("Choose Folder…", () => Browse(folders: true)), 484, 42, 116, 28);
        content.Add(
            Theme.WrappingLabel(
                "macOS opens the target as if it were double-clicked in Finder. Choose the final file directly " +
                "to replace “open folder, then click”. Output must be on.",
                Theme.Mono(11)),
            20, 80, 580, 46);
        content.Add(error, 20, 132, 580, 16);
        content.Add(cancel, 400, 172, 96, 28);
        content.Add(use, 504, 172, 96, 28);
        panel.ContentView = content;
        panel.InitialFirstResponder = field;
        parent.BeginSheet(panel, _ => { });
    }

    /// <summary>
    /// Captures a key combination as shared keys. Completes with null on cancel.
    /// </summary>
    internal static void CaptureShortcut(NSWindow parent, Action<IReadOnlyList<Ack05KeyboardKey>?> completion)
    {
        var panel = CreatePanel("Capture Keyboard Shortcut", 480, 220);
        var content = new FlippedLayout(panel.ContentView!.Bounds.Size);
        var capture = new KeyCaptureView();
        var done = false;
        NSButton? use = null;

        void Finish(IReadOnlyList<Ack05KeyboardKey>? keys)
        {
            if (done)
            {
                return;
            }

            done = true;
            parent.EndSheet(panel);
            panel.OrderOut(null);
            completion(keys);
        }

        capture.Changed += () => use!.Enabled = capture.Keys.Count > 0;
        var cancel = Theme.Button("Cancel", () => Finish(null));
        use = Theme.Button("Use Shortcut", () => Finish(capture.Keys));
        use.Enabled = false;
        var clear = Theme.Button("Clear", capture.Clear);
        content.Add(
            Theme.Label("Press the shortcut now. Modifiers and the main key are captured together.", Theme.Mono(11), Theme.Ink),
            20, 16, 440, 18);
        content.Add(capture, 20, 42, 440, 74);
        content.Add(
            Theme.Label("Keys macOS cannot send are ignored. Esc and Return are captured too.", Theme.Mono(10), Theme.Muted),
            20, 124, 440, 16);
        content.Add(clear, 20, 172, 90, 28);
        content.Add(cancel, 246, 172, 96, 28);
        content.Add(use, 350, 172, 110, 28);
        panel.ContentView = content;
        panel.InitialFirstResponder = capture;
        parent.BeginSheet(panel, _ => { });
        panel.MakeFirstResponder(capture);
    }

    private static NSPanel CreatePanel(string title, double width, double height)
    {
        var panel = new NSPanel(
            new CGRect(0, 0, width, height),
            NSWindowStyle.Titled,
            NSBackingStore.Buffered,
            deferCreation: false)
        {
            Title = title,
        };
        panel.ReleaseWhenClosed(false);
        return panel;
    }

    private sealed class FlippedLayout : NSView
    {
        internal FlippedLayout(CGSize size)
            : base(new CGRect(CGPoint.Empty, size))
        {
        }

        public override bool IsFlipped => true;

        internal void Add(NSView view, double x, double y, double width, double height)
        {
            view.Frame = new CGRect(x, y, width, height);
            AddSubview(view);
        }
    }
}

/// <summary>
/// Focusable box that records the last key combination pressed, including key equivalents
/// such as ⌘Q that would otherwise reach the menu bar.
/// </summary>
internal sealed class KeyCaptureView : NSView
{
    private static readonly (NSEventModifierMask Mask, Ack05KeyboardKey Key)[] Modifiers =
    [
        (NSEventModifierMask.ControlKeyMask, Ack05KeyboardKey.LeftControl),
        (NSEventModifierMask.AlternateKeyMask, Ack05KeyboardKey.LeftAlt),
        (NSEventModifierMask.ShiftKeyMask, Ack05KeyboardKey.LeftShift),
        (NSEventModifierMask.CommandKeyMask, Ack05KeyboardKey.LeftWindows),
    ];

    private IReadOnlyList<Ack05KeyboardKey> _keys = [];

    internal KeyCaptureView()
    {
        AccessibilityElement = true;
        AccessibilityRole = NSAccessibilityRoles.TextFieldRole;
        AccessibilityLabel = "Shortcut capture area";
        AccessibilityValue = new NSString("Waiting for input");
    }

    internal event Action? Changed;

    internal IReadOnlyList<Ack05KeyboardKey> Keys => _keys;

    public override bool IsFlipped => true;

    public override bool AcceptsFirstResponder() => true;

    internal void Clear() => SetKeys([]);

    public override void DrawRect(CGRect dirtyRect)
    {
        var focused = Window?.FirstResponder == this;
        Theme.FillStroke(Bounds.Inset(1, 1), 10, Theme.Raised, focused ? Theme.Ink : Theme.Border, focused ? 2 : 1);
        var text = _keys.Count == 0 ? "Waiting for input…" : $"{MacNames.CompactChord(_keys)}   {MacNames.FullChord(_keys)}";
        Theme.DrawText(text, Bounds.Inset(12, 0), Theme.Mono(_keys.Count == 0 ? 13 : 15, bold: _keys.Count > 0), _keys.Count == 0 ? Theme.Muted : Theme.Ink);
    }

    public override bool BecomeFirstResponder()
    {
        NeedsDisplay = true;
        return true;
    }

    public override bool ResignFirstResponder()
    {
        NeedsDisplay = true;
        return true;
    }

    public override void MouseDown(NSEvent theEvent) => Window?.MakeFirstResponder(this);

    public override void KeyDown(NSEvent theEvent) => Capture(theEvent);

    public override bool PerformKeyEquivalent(NSEvent theEvent)
    {
        if (Window?.FirstResponder != this)
        {
            return false;
        }

        Capture(theEvent);
        return true;
    }

    public override void FlagsChanged(NSEvent theEvent)
    {
        if (!MacKeyCodeMap.TryGetKey(theEvent.KeyCode, out var key) || !Ack05ActionFormatting.IsModifier(key))
        {
            return;
        }

        // A lone modifier press is a valid shortcut (for example Right Command).
        var pressed = ModifierKeys(theEvent.ModifierFlags);
        if (pressed.Count == 1)
        {
            SetKeys([key]);
        }
    }

    private void Capture(NSEvent theEvent)
    {
        if (!MacKeyCodeMap.TryGetKey(theEvent.KeyCode, out var main) || !MacKeyCodeMap.IsSupported(main))
        {
            NSBeep();
            return;
        }

        var keys = ModifierKeys(theEvent.ModifierFlags);
        if (!keys.Contains(main))
        {
            keys.Add(main);
        }

        SetKeys(keys);
    }

    private static List<Ack05KeyboardKey> ModifierKeys(NSEventModifierMask flags) =>
        Modifiers.Where(item => (flags & item.Mask) != 0).Select(item => item.Key).ToList();

    private void SetKeys(IReadOnlyList<Ack05KeyboardKey> keys)
    {
        _keys = keys.Distinct().ToArray();
        AccessibilityValue = new NSString(_keys.Count == 0 ? "Waiting for input" : MacNames.FullChord(_keys));
        NeedsDisplay = true;
        Changed?.Invoke();
    }

    private static void NSBeep() => AppKitFramework.NSBeep();
}
