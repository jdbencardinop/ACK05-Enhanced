using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using Foundation;

namespace Ack05Enhanced.Mac.Views;

/// <summary>
/// Root content view: header, context bar, workspace body, and status bar on the canvas.
/// Layout mirrors the Windows workbench while using native AppKit controls.
/// </summary>
internal sealed class WorkbenchView : FlippedView
{
    internal static readonly string[] Workspaces = ["Keymap", "Tap & Hold", "Combos", "Radial Menus", "Profiles"];

    private const double Margin = 24;
    private const double HeaderHeight = 64;
    private const double ContextHeight = 44;
    private const double StatusHeight = 30;

    private readonly NSTextField _brand = Theme.Label("Instrument Workbench", Theme.Mono(15), Theme.Ink);
    private readonly NSTextField _brandCaption = Theme.Label("ACK05 Enhanced  •  Keymap Editor", Theme.Mono(10), Theme.Muted);
    private readonly NSTextField _profileLabel = Theme.Label("PROFILE", Theme.Caption, Theme.Muted);
    private readonly NSTextField _layerLabel = Theme.Label("LAYER", Theme.Caption, Theme.Muted);
    private readonly NSTextField _contextInfo = Theme.Label(string.Empty, Theme.Mono(11), Theme.Muted);
    private readonly NSTextField _statusText = Theme.Label("Ready.", Theme.Mono(11), Theme.Ink);
    private readonly NSTextField _documentText = Theme.Label(string.Empty, Theme.Mono(11), Theme.Muted);
    private readonly Dictionary<string, NSView> _bodies = new(StringComparer.Ordinal);
    private NSView? _body;

    internal WorkbenchView()
    {
        WorkspacePicker = NSSegmentedControl.FromLabels(Workspaces, NSSegmentSwitchTracking.SelectOne, () => { });
        WorkspacePicker.SelectedSegment = 0;
        WorkspacePicker.SegmentStyle = NSSegmentStyle.Rounded;
        Theme.SetAccessibilityLabel(WorkspacePicker, "Workspace");

        Live = Theme.Button("Output OFF", () => { });
        Live.ToolTip = "Turn ACK05 device capture and macOS keyboard, mouse, and media output on or off.";
        Undo = SymbolButton("arrow.uturn.backward", "Undo");
        Redo = SymbolButton("arrow.uturn.forward", "Redo");
        Revert = Theme.Button("Revert", () => { });
        Save = Theme.Button("Save", () => { });
        Save.KeyEquivalent = string.Empty;
        More = new NSPopUpButton(new CGRect(0, 0, 44, 28), pullsDown: true) { BezelStyle = NSBezelStyle.Rounded };
        More.AddItem("•••");
        Theme.SetAccessibilityLabel(More, "More file commands");

        Profiles = new NSPopUpButton { Font = Theme.Body };
        Theme.SetAccessibilityLabel(Profiles, "Profile");
        AddProfile = Theme.Button("+", () => { });
        AddProfile.ToolTip = "Add a profile";
        Theme.SetAccessibilityLabel(AddProfile, "Add profile");
        Layers = NSSegmentedControl.FromLabels(["0"], NSSegmentSwitchTracking.SelectOne, () => { });
        Theme.SetAccessibilityLabel(Layers, "Layer");
        AddLayer = Theme.Button("+", () => { });
        AddLayer.ToolTip = "Add a layer";
        Theme.SetAccessibilityLabel(AddLayer, "Add layer");
        RemoveLayer = Theme.Button("−", () => { });
        RemoveLayer.ToolTip = "Remove the last layer";
        Theme.SetAccessibilityLabel(RemoveLayer, "Remove last layer");
        EditScope = new NSPopUpButton { Font = Theme.Body };
        foreach (var scope in Enum.GetValues<Ack05Scope>())
        {
            EditScope.AddItem(scope.Label());
        }
        EditScope.SelectItem(0);
        Theme.SetAccessibilityLabel(EditScope, "Editing scope");
        EditScope.ToolTip = "Edit the shared default or a platform override. Output always uses macOS.";
        UseShared = Theme.Button("Use shared", () => { });
        UseShared.ToolTip = "Remove this key's override for the selected platform";

        _statusText.Selectable = true;
        foreach (var view in new NSView[]
                 {
                     _brand, _brandCaption, WorkspacePicker, More, Live, Undo, Redo, Revert, Save,
                     _profileLabel, Profiles, AddProfile, _layerLabel, Layers, AddLayer, RemoveLayer, _contextInfo,
                     EditScope, UseShared, _statusText, _documentText,
                 })
        {
            AddSubview(view);
        }
    }

    internal NSSegmentedControl WorkspacePicker { get; }

    internal NSButton Live { get; }

    internal NSButton Undo { get; }

    internal NSButton Redo { get; }

    internal NSButton Revert { get; }

    internal NSButton Save { get; }

    internal NSPopUpButton More { get; }

    internal NSPopUpButton Profiles { get; }

    internal NSButton AddProfile { get; }

    internal NSSegmentedControl Layers { get; }

    internal NSButton AddLayer { get; }

    internal NSButton RemoveLayer { get; }

    internal NSPopUpButton EditScope { get; }

    internal NSButton UseShared { get; }

    internal string Status
    {
        get => _statusText.StringValue;
        set
        {
            _statusText.StringValue = value;
            _statusText.ToolTip = value;
        }
    }

    internal string DocumentStatus
    {
        get => _documentText.StringValue;
        set
        {
            _documentText.StringValue = value;
            NeedsLayout = true;
        }
    }

    internal string ContextInfo
    {
        get => _contextInfo.StringValue;
        set => _contextInfo.StringValue = value;
    }

    internal void AddWorkspace(string name, NSView body)
    {
        _bodies[name] = body;
        body.Hidden = true;
        AddSubview(body);
    }

    internal void ShowWorkspace(string name)
    {
        foreach (var (key, body) in _bodies)
        {
            body.Hidden = !string.Equals(key, name, StringComparison.Ordinal);
        }

        _body = _bodies.GetValueOrDefault(name);
        WorkspacePicker.SelectedSegment = Array.IndexOf(Workspaces, name);
        var showsLayers = name is "Keymap" or "Tap & Hold" or "Combos" or "Radial Menus";
        _layerLabel.Hidden = Layers.Hidden = AddLayer.Hidden = RemoveLayer.Hidden = !showsLayers;
        EditScope.Hidden = name is not ("Keymap" or "Tap & Hold" or "Profiles");
        UseShared.Hidden = name is not ("Keymap" or "Tap & Hold");
        NeedsLayout = true;
    }

    internal void SetLayerLabels(IReadOnlyList<string> labels, int selected)
    {
        Layers.SegmentCount = labels.Count;
        for (var index = 0; index < labels.Count; index++)
        {
            Layers.SetLabel(labels[index], index);
            Layers.SetWidth(34, index);
        }

        Layers.SelectedSegment = selected;
        NeedsLayout = true;
    }

    internal void SetLive(string title, NSColor dot, string accessibilityLabel)
    {
        var text = new NSMutableAttributedString($"●  {title}");
        text.AddAttributes(new NSStringAttributes { Font = Theme.Mono(12, bold: true), ForegroundColor = Theme.Ink }, new NSRange(0, text.Length));
        text.AddAttributes(new NSStringAttributes { ForegroundColor = dot }, new NSRange(0, 1));
        var paragraph = new NSMutableParagraphStyle { Alignment = NSTextAlignment.Center };
        text.AddAttributes(new NSStringAttributes { ParagraphStyle = paragraph }, new NSRange(0, text.Length));
        Live.AttributedTitle = text;
        Theme.SetAccessibilityLabel(Live, accessibilityLabel);
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        Theme.Canvas.SetFill();
        NSGraphics.RectFill(Bounds);
        var statusTop = Bounds.Height - StatusHeight;
        Theme.Surface.SetFill();
        NSGraphics.RectFill(new CGRect(0, statusTop, Bounds.Width, StatusHeight));
        Theme.SoftBorder.SetFill();
        NSGraphics.RectFill(new CGRect(0, statusTop, Bounds.Width, 1));
    }

    protected override void LayoutChildren()
    {
        var width = (double)Bounds.Width;
        var height = (double)Bounds.Height;
        var inner = width - (Margin * 2);

        // Header: brand, workspace picker, and document/output actions on the right.
        var right = Margin + inner;
        foreach (var (button, buttonWidth) in new (NSView, double)[]
                 {
                     (Save, 72), (Revert, 76), (Redo, 36), (Undo, 36), (Live, 132), (More, 52),
                 })
        {
            right -= buttonWidth;
            button.Frame = new CGRect(right, 18, buttonWidth, 28);
            right -= 6;
        }

        WorkspacePicker.SizeToFit();
        var pickerWidth = (double)WorkspacePicker.Frame.Width;
        var brandWidth = 232.0;
        var showBrand = Margin + brandWidth + pickerWidth + 24 <= right;
        _brand.Hidden = _brandCaption.Hidden = !showBrand;
        _brand.Frame = new CGRect(Margin, 12, brandWidth, 22);
        _brandCaption.Frame = new CGRect(Margin, 36, brandWidth, 16);
        var pickerX = showBrand ? Margin + brandWidth : Margin;
        WorkspacePicker.Frame = new CGRect(pickerX, 18, Math.Min(pickerWidth, Math.Max(0, right - pickerX - 12)), 28);

        // Context bar: profile, layer tabs, and a muted summary.
        var y = HeaderHeight + 8;
        _profileLabel.Frame = new CGRect(Margin, y + 6, 62, 16);
        Profiles.Frame = new CGRect(Margin + 64, y, 220, 28);
        AddProfile.Frame = new CGRect(Margin + 288, y, 32, 28);
        var x = Margin + 352;
        if (!Layers.Hidden)
        {
            _layerLabel.Frame = new CGRect(x, y + 6, 50, 16);
            Layers.SizeToFit();
            Layers.Frame = new CGRect(x + 52, y + 1, Layers.Frame.Width, 26);
            x += 52 + (double)Layers.Frame.Width + 8;
            AddLayer.Frame = new CGRect(x, y, 32, 28);
            RemoveLayer.Frame = new CGRect(x + 34, y, 32, 28);
            x += 90;
        }

        if (!EditScope.Hidden)
        {
            EditScope.Frame = new CGRect(x, y, 116, 28);
            x += 120;
            if (!UseShared.Hidden)
            {
                UseShared.Frame = new CGRect(x, y, 112, 28);
                x += 120;
            }
        }

        var remaining = Math.Max(0, Margin + inner - x);
        _contextInfo.Hidden = remaining < 180;
        _contextInfo.Frame = new CGRect(x, y + 6, remaining, 16);
        _contextInfo.Alignment = NSTextAlignment.Right;

        var bodyTop = HeaderHeight + ContextHeight + 4;
        var bodyBottom = height - StatusHeight - 14;
        if (_body is not null)
        {
            _body.Frame = new CGRect(Margin, bodyTop, inner, Math.Max(0, bodyBottom - bodyTop));
        }

        var documentWidth = Math.Min(360, inner / 3);
        _statusText.Frame = new CGRect(Margin, height - StatusHeight + 7, inner - documentWidth - 12, 16);
        _documentText.Frame = new CGRect(Margin + inner - documentWidth, height - StatusHeight + 7, documentWidth, 16);
        _documentText.Alignment = NSTextAlignment.Right;
    }

    private static NSButton SymbolButton(string symbol, string label)
    {
        var image = NSImage.GetSystemSymbol(symbol, label);
        var button = image is null ? Theme.Button(label, () => { }) : NSButton.CreateButton(image, () => { });
        button.BezelStyle = NSBezelStyle.Rounded;
        button.ToolTip = label;
        Theme.SetAccessibilityLabel(button, label);
        return button;
    }
}

/// <summary>Keymap workspace: device map and inspector on top, action library below.</summary>
internal sealed class KeymapWorkspaceView : FlippedView
{
    private const double InspectorWidth = 340;
    private const double Gap = 12;

    private readonly PanelView _mapPanel = new() { Fill = Theme.Canvas, Inset = 10 };
    private readonly PanelView _inspectorPanel = new() { Inset = 18 };
    private readonly PanelView _palettePanel = new() { Inset = 14 };

    internal KeymapWorkspaceView(DeviceMapView map, InspectorView inspector, ActionPaletteView palette)
    {
        _mapPanel.SetContent(map);
        _inspectorPanel.SetContent(inspector);
        _palettePanel.SetContent(palette);
        AddSubview(_mapPanel);
        AddSubview(_inspectorPanel);
        AddSubview(_palettePanel);
    }

    protected override void LayoutChildren()
    {
        var width = (double)Bounds.Width;
        var height = (double)Bounds.Height;
        var paletteHeight = Math.Clamp(height * 0.4, 240, 320);
        var topHeight = Math.Max(0, height - paletteHeight - Gap);
        var inspectorWidth = Math.Min(InspectorWidth, width * 0.4);
        _mapPanel.Frame = new CGRect(0, 0, Math.Max(0, width - inspectorWidth - Gap), topHeight);
        _inspectorPanel.Frame = new CGRect(width - inspectorWidth, 0, inspectorWidth, topHeight);
        _palettePanel.Frame = new CGRect(0, topHeight + Gap, width, paletteHeight);
    }
}

/// <summary>Single rounded panel that fills a workspace body.</summary>
internal sealed class SinglePanelWorkspace : FlippedView
{
    private readonly PanelView _panel = new() { Inset = 28 };

    internal SinglePanelWorkspace(NSView content)
    {
        _panel.SetContent(content);
        AddSubview(_panel);
    }

    protected override void LayoutChildren() => _panel.Frame = Bounds;
}
