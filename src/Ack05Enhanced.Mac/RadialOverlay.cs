using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS;
using AppKit;
using CoreGraphics;

namespace Ack05Enhanced.Mac;

internal sealed class RadialOverlay : NSPanel
{
    internal RadialWheel Wheel { get; } = new();

    internal RadialOverlay()
        : base(new CGRect(0, 0, MacRadialOverlay.Size, MacRadialOverlay.Size),
            NSWindowStyle.Borderless | NSWindowStyle.NonactivatingPanel, NSBackingStore.Buffered, false)
    {
        ReleaseWhenClosed(false);
        IsOpaque = false;
        BackgroundColor = NSColor.Clear;
        HasShadow = false;
        IgnoresMouseEvents = true;
        HidesOnDeactivate = false;
        CanHide = false;
        Level = NSWindowLevel.Floating;
        CollectionBehavior = NSWindowCollectionBehavior.CanJoinAllSpaces |
            NSWindowCollectionBehavior.FullScreenAuxiliary | NSWindowCollectionBehavior.IgnoresCycle;
        ContentView = Wheel;
    }

    public override bool CanBecomeKeyWindow => false;
    public override bool CanBecomeMainWindow => false;

    internal void Present(Ack05RadialMenuState state, bool preview)
    {
        var pointer = NSEvent.CurrentMouseLocation;
        var screen = NSScreen.Screens.FirstOrDefault(s => s.Frame.Contains(pointer)) ?? NSScreen.MainScreen;
        if (screen?.VisibleFrame is not { } area || area.Width <= 0 || area.Height <= 0)
        {
            OrderOut(null);
            return;
        }

        var (x, y, side) = MacRadialOverlay.Place(state.Position, pointer.X, pointer.Y,
            area.X, area.Y, area.Width, area.Height);
        SetFrame(new CGRect(x, y, side, side), false);
        Wheel.Load(state, preview);
        if (!IsVisible) OrderFrontRegardless();
    }
}

internal sealed class RadialWheel : FlippedView
{
    private const int Center = MacRadialOverlay.Size / 2;
    private const int Radius = 123;
    private readonly NSImageView[] _icons = new NSImageView[8];
    private Ack05RadialMenuState _state;
    private bool _preview;

    internal RadialWheel()
    {
        for (var i = 0; i < _icons.Length; i++)
        {
            _icons[i] = new NSImageView { ImageScaling = NSImageScale.ProportionallyUpOrDown };
            AddSubview(_icons[i]);
        }
    }

    internal void Load(Ack05RadialMenuState state, bool preview)
    {
        _state = state;
        _preview = preview;
        // Keep one drawing coordinate system even on displays smaller than the wheel.
        Bounds = new CGRect(0, 0, MacRadialOverlay.Size, MacRadialOverlay.Size);
        for (var i = 0; i < _icons.Length; i++)
        {
            var icon = _icons[i];
            icon.Hidden = i >= state.Labels.Length;
            if (icon.Hidden) continue;
            var symbol = state.ActionKinds[i] switch
            {
                Ack05ActionKind.KeyboardChord => "keyboard",
                Ack05ActionKind.ToggleLayer => "square.stack",
                Ack05ActionKind.OpenTarget => "arrow.up.forward.app",
                Ack05ActionKind.MouseWheel => "arrow.up.arrow.down",
                _ => "minus.circle",
            };
            var point = Point(83, Angle(i));
            icon.Frame = new CGRect(point.X - 13, point.Y - 17, 26, 21);
            icon.Image = NSImage.GetSystemSymbol(symbol, state.Labels[i]);
            icon.ContentTintColor = i == state.SelectedIndex ? Theme.OnInk : Theme.Ink;
        }
        NeedsDisplay = true;
    }

    private double Angle(int index) => 360.0 * index / _state.Labels.Length - 90;

    private static CGPoint Point(double radius, double angle)
    {
        var radians = angle * Math.PI / 180;
        return new CGPoint(Center + radius * Math.Cos(radians), Center + radius * Math.Sin(radians));
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        if (!_state.IsOpen) return;
        var half = 180.0 / _state.Labels.Length;
        var center = new CGPoint(Center, Center);
        var halo = Radius + 2;
        Theme.FillStroke(new CGRect(Center - halo, Center - halo, halo * 2, halo * 2),
            halo, Theme.Raised, null, 0);
        for (var i = 0; i < _state.Labels.Length; i++)
        {
            var angle = Angle(i);
            var selected = i == _state.SelectedIndex;
            var fill = selected ? Theme.Ink : Theme.Raised;
            var text = selected ? Theme.OnInk : Theme.Ink;
            using var wedge = new NSBezierPath();
            wedge.MoveTo(center);
            wedge.AppendPathWithArc(center, Radius, (nfloat)(angle - half), (nfloat)(angle + half), false);
            wedge.ClosePath();
            fill.SetFill();
            wedge.Fill();
            Theme.Ink.SetStroke();
            wedge.LineWidth = 1.5f;
            wedge.Stroke();
            var mark = Point(83, angle);
            Theme.DrawText($"{i + 1}", new CGRect(mark.X - 12, mark.Y + 6, 24, 14), Theme.Caption, text);

            var vertical = Math.Abs(mark.X - Center) < 1;
            var label = Point(vertical ? 190 : 193, angle);
            using var leader = new NSBezierPath();
            leader.MoveTo(Point(Radius + 4, angle));
            leader.LineTo(label);
            Theme.Raised.SetStroke();
            leader.LineWidth = 4;
            leader.Stroke();
            Theme.Ink.SetStroke();
            leader.LineWidth = 1.5f;
            leader.Stroke();
            var width = vertical ? 250 : 124;
            var rect = new CGRect(label.X - width / 2, label.Y - 15, width, 30);
            if (selected) Theme.FillStroke(rect.Inset(-2, -2), 12, Theme.Raised, null, 0);
            Theme.FillStroke(rect, 10, fill, Theme.Ink, 1.5f);
            Theme.DrawText(_state.Labels[i], rect.Inset(6, 0), Theme.Mono(11, selected), text);
            if (selected && _state.Labels[i].Length > 16)
            {
                var caption = new CGRect(32, 476, 456, 30);
                Theme.FillStroke(caption, 10, fill, text, 1.5f);
                Theme.DrawText(_state.Labels[i], caption.Inset(6, 0), Theme.Body, text);
            }
        }
        Theme.FillStroke(new CGRect(Center - 41, Center - 41, 82, 82), 41, Theme.Surface, Theme.Ink, 1.5f);
        var hint = _preview ? "PREVIEW" : _state.SelectedIndex < 0 ? "SELECT" : "RELEASE";
        Theme.DrawText(hint, new CGRect(Center - 38, Center - 10, 76, 20), Theme.Caption, Theme.Ink);
    }
}
