using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using Foundation;

namespace Ack05Enhanced.Mac.Views;

/// <summary>
/// Custom-drawn ACK05 map: ten keys plus a roller with CCW/CW/press zones. Mirrors the
/// Windows device map geometry so both editors read as the same instrument.
/// </summary>
internal sealed class DeviceMapView : NSView
{
    internal const string PaletteDragType = "io.github.jdbencardinop.ack05enhanced.palette-selection";

    private const double Aspect = 1.82;
    private const double LabelHeight = 22;

    private static readonly (Ack05Control Control, double X, double Y, double W, double H)[] KeyLayout =
    [
        (Ack05Control.K1, 0.400, 0.135, 0.125, 0.230),
        (Ack05Control.K2, 0.540, 0.135, 0.125, 0.230),
        (Ack05Control.K3, 0.680, 0.135, 0.125, 0.230),
        (Ack05Control.K7, 0.820, 0.135, 0.125, 0.480),
        (Ack05Control.K4, 0.400, 0.405, 0.125, 0.230),
        (Ack05Control.K5, 0.540, 0.405, 0.125, 0.230),
        (Ack05Control.K6, 0.680, 0.405, 0.125, 0.230),
        (Ack05Control.K8, 0.400, 0.675, 0.125, 0.230),
        (Ack05Control.K9, 0.540, 0.675, 0.265, 0.230),
        (Ack05Control.K10, 0.820, 0.675, 0.125, 0.230),
    ];

    private readonly Dictionary<Ack05Control, Ack05Action> _actions = new();
    private readonly Dictionary<Ack05Control, ControlElement> _elements = new();
    private Ack05Profile? _profile;
    private int _layerIndex;
    private Ack05Control? _selected;
    private Ack05Control? _hovered;
    private Ack05Control? _dropTarget;
    private NSTrackingArea? _tracking;

    internal DeviceMapView()
    {
        RegisterForDraggedTypes([PaletteDragType]);
        foreach (var control in Ack05ConfigurationEditing.BindingControls)
        {
            _elements[control] = new ControlElement(this, control);
        }

        AccessibilityElement = true;
        AccessibilityRole = NSAccessibilityRoles.GroupRole;
        AccessibilityLabel = "ACK05 device map";
        AccessibilityHelp = "Select a key or roller direction to edit its action. Arrow keys move between controls; 1–9 and 0 select K1–K10.";
        AccessibilityChildren = Ack05ConfigurationEditing.BindingControls.Select(control => (NSObject)_elements[control]).ToArray();
    }

    internal event Action<Ack05Control>? ControlSelected;

    internal event Action<Ack05Control>? MemberPicked;

    internal event Action<Ack05Control>? ActionDropped;

    public override bool IsFlipped => true;

    public override bool AcceptsFirstResponder() => true;

    public override bool AcceptsFirstMouse(NSEvent? theEvent) => true;

    public override bool CanBecomeKeyView => true;

    internal Ack05Control? SelectedControl
    {
        get => _selected;
        set
        {
            if (_selected == value)
            {
                return;
            }

            _selected = value;
            UpdateAccessibility();
            NeedsDisplay = true;
        }
    }

    private Ack05Scope _scope;
    private string? _highlightedDefinition;
    private Ack05Control[] _members = [];

    internal void HighlightMembers(Ack05Control[] members)
    {
        _members = members;
        UpdateAccessibility();
        NeedsDisplay = true;
    }

    internal void HighlightDefinition(string? id)
    {
        _highlightedDefinition = id;
        NeedsDisplay = true;
    }

    private bool IsAssigned(Ack05Control control) => _members.Contains(control) || _highlightedDefinition is not null &&
        string.Equals(ActionFor(control).TapHoldId, _highlightedDefinition, StringComparison.OrdinalIgnoreCase);

    internal void Load(Ack05Profile profile, int layerIndex, Ack05Scope scope)
    {
        _scope = scope;
        _profile = profile;
        _layerIndex = layerIndex;
        _actions.Clear();
        foreach (var control in Ack05ConfigurationEditing.BindingControls)
        {
            _actions[control] = Ack05ConfigurationEditing.BindingAction(profile, layerIndex, control, scope);
        }

        UpdateAccessibility();
        NeedsDisplay = true;
    }

    public override void SetFrameSize(CGSize newSize)
    {
        base.SetFrameSize(newSize);
        UpdateAccessibility();
        Window?.InvalidateCursorRectsForView(this);
    }

    public override void DrawRect(CGRect dirtyRect)
    {
        Theme.DrawText(
            $"ACK05  •  Layer {_layerIndex}",
            new CGRect(10, 0, Bounds.Width - 20, (nfloat)LabelHeight),
            Theme.Mono(11, bold: true),
            Theme.Muted,
            NSTextAlignment.Left);

        var frame = DeviceFrame();
        if (frame.Width <= 0 || frame.Height <= 0)
        {
            return;
        }

        var body = new CGRect(
            frame.X + (frame.Width * 0.07),
            frame.Y + (frame.Height * 0.10),
            frame.Width * 0.91,
            frame.Height * 0.86);
        Theme.FillStroke(body, (nfloat)Math.Max(12, frame.Height / 18), Theme.Surface, Theme.Ink, 2);

        foreach (var (control, x, y, w, h) in KeyLayout)
        {
            DrawKey(control, Scale(frame, x, y, w, h));
        }

        DrawRoller(DialRect(frame));
    }

    public override void ResetCursorRects()
    {
        var frame = DeviceFrame();
        if (frame.Width <= 0)
        {
            return;
        }

        foreach (var (_, x, y, w, h) in KeyLayout)
        {
            AddCursorRect(Scale(frame, x, y, w, h), NSCursor.PointingHandCursor);
        }

        AddCursorRect(DialRect(frame), NSCursor.PointingHandCursor);
    }

    public override void UpdateTrackingAreas()
    {
        base.UpdateTrackingAreas();
        if (_tracking is not null)
        {
            RemoveTrackingArea(_tracking);
        }

        _tracking = new NSTrackingArea(
            Bounds,
            NSTrackingAreaOptions.MouseMoved |
            NSTrackingAreaOptions.MouseEnteredAndExited |
            NSTrackingAreaOptions.ActiveInKeyWindow |
            NSTrackingAreaOptions.InVisibleRect,
            this,
            null);
        AddTrackingArea(_tracking);
    }

    public override void MouseMoved(NSEvent theEvent) => SetHovered(ControlAt(LocalPoint(theEvent)));

    public override void MouseExited(NSEvent theEvent) => SetHovered(null);

    public override void MouseDown(NSEvent theEvent)
    {
        Window?.MakeFirstResponder(this);
        if (ControlAt(LocalPoint(theEvent)) is { } control)
        {
            Select(control);
        }
    }

    public override void KeyDown(NSEvent theEvent)
    {
        if (MemberPicked is not null && theEvent.KeyCode is 36 or 49 or 76 && _selected is { } member)
        {
            if (!theEvent.IsARepeat) MemberPicked(member);
            return;
        }
        var characters = theEvent.CharactersIgnoringModifiers ?? string.Empty;
        if (characters.Length == 1 && char.IsDigit(characters[0]))
        {
            var digit = characters[0] - '0';
            Select(digit == 0 ? Ack05Control.K10 : (Ack05Control)(digit - 1));
            return;
        }

        (double X, double Y)? direction = theEvent.KeyCode switch
        {
            123 => (-1, 0),
            124 => (1, 0),
            125 => (0, 1),
            126 => (0, -1),
            _ => null,
        };
        if (direction is { } vector)
        {
            Select(Neighbor(vector.X, vector.Y), activate: false);
            return;
        }

        base.KeyDown(theEvent);
    }

    public override bool BecomeFirstResponder()
    {
        NeedsDisplay = true;
        return base.BecomeFirstResponder();
    }

    public override bool ResignFirstResponder()
    {
        NeedsDisplay = true;
        return base.ResignFirstResponder();
    }

    public override void DrawFocusRingMask()
    {
        if (_selected is { } control && TargetRect(control) is { } rect)
        {
            Theme.Rounded(rect.Inset(2, 2), (nfloat)Math.Max(8, Math.Min(rect.Width, rect.Height) / 7)).Fill();
        }
    }

    public override CGRect FocusRingMaskBounds =>
        _selected is { } control && TargetRect(control) is { } rect ? rect : CGRect.Empty;

    public override NSDragOperation DraggingEntered(INSDraggingInfo sender) => UpdateDrop(sender);

    public override NSDragOperation DraggingUpdated(INSDraggingInfo sender) => UpdateDrop(sender);

    public override void DraggingExited(INSDraggingInfo? sender) => SetDropTarget(null);

    public override bool PerformDragOperation(INSDraggingInfo sender)
    {
        var target = DropTargetAt(sender);
        SetDropTarget(null);
        if (target is not { } control)
        {
            return false;
        }

        ActionDropped?.Invoke(control);
        return true;
    }

    private void Select(Ack05Control control, bool activate = true)
    {
        SelectedControl = control;
        NoteFocusRingMaskChanged();
        ControlSelected?.Invoke(control);
        if (activate) MemberPicked?.Invoke(control);
    }

    private void SetHovered(Ack05Control? control)
    {
        if (_hovered != control)
        {
            _hovered = control;
            NeedsDisplay = true;
        }
    }

    private void SetDropTarget(Ack05Control? control)
    {
        if (_dropTarget != control)
        {
            _dropTarget = control;
            NeedsDisplay = true;
        }
    }

    private NSDragOperation UpdateDrop(INSDraggingInfo info)
    {
        var target = DropTargetAt(info);
        SetDropTarget(target);
        return target is null ? NSDragOperation.None : NSDragOperation.Copy;
    }

    private Ack05Control? DropTargetAt(INSDraggingInfo info)
    {
        if (info.DraggingPasteboard.Types?.Contains(PaletteDragType) != true)
        {
            return null;
        }

        var control = ControlAt(ConvertPointFromView(info.DraggingLocation, null));
        return control is >= Ack05Control.K1 and <= Ack05Control.K10 ? control : null;
    }

    private CGPoint LocalPoint(NSEvent theEvent) => ConvertPointFromView(theEvent.LocationInWindow, null);

    private CGRect DeviceFrame()
    {
        var available = new CGRect(8, LabelHeight + 6, Bounds.Width - 16, Bounds.Height - LabelHeight - 12);
        if (available.Width <= 0 || available.Height <= 0)
        {
            return CGRect.Empty;
        }

        var width = Math.Min((double)available.Width, available.Height * Aspect);
        var height = Math.Min((double)available.Height, width / Aspect);
        return new CGRect(
            available.X + ((available.Width - width) / 2),
            available.Y + ((available.Height - height) / 2),
            width,
            height);
    }

    private static CGRect Scale(CGRect frame, double x, double y, double w, double h) =>
        new(frame.X + (frame.Width * x), frame.Y + (frame.Height * y), frame.Width * w, frame.Height * h);

    private static CGRect DialRect(CGRect frame)
    {
        var area = Scale(frame, 0.025, 0.035, 0.325, 0.585);
        var size = Math.Max(1, Math.Min(area.Width, area.Height) - 2);
        return new CGRect(area.X + ((area.Width - size) / 2), area.Y + ((area.Height - size) / 2), size, size);
    }

    private static CGRect InnerDial(CGRect dial) => dial.Inset(dial.Width * 0.32f, dial.Height * 0.32f);

    // Both pills sit on a chord below the press button and stay inside the dial outline.
    private static CGRect DirectionRect(CGRect dial, bool clockwise) => new(
        clockwise ? dial.X + (dial.Width * 0.51) : dial.X + (dial.Width * 0.15),
        dial.Bottom - (dial.Height * 0.3),
        dial.Width * 0.34,
        dial.Height / 6);

    private CGRect? TargetRect(Ack05Control control)
    {
        var frame = DeviceFrame();
        if (frame.Width <= 0)
        {
            return null;
        }

        foreach (var (key, x, y, w, h) in KeyLayout)
        {
            if (key == control)
            {
                return Scale(frame, x, y, w, h);
            }
        }

        var dial = DialRect(frame);
        return control switch
        {
            Ack05Control.RollerPress => InnerDial(dial),
            Ack05Control.RollerClockwise => DirectionRect(dial, clockwise: true),
            Ack05Control.RollerCounterClockwise => DirectionRect(dial, clockwise: false),
            _ => null,
        };
    }

    private Ack05Control? ControlAt(CGPoint point)
    {
        var frame = DeviceFrame();
        if (frame.Width <= 0)
        {
            return null;
        }

        foreach (var (control, x, y, w, h) in KeyLayout)
        {
            if (Scale(frame, x, y, w, h).Contains(point))
            {
                return control;
            }
        }

        var dial = DialRect(frame);
        var dx = point.X - dial.GetMidX();
        var dy = point.Y - dial.GetMidY();
        var distanceSquared = (dx * dx) + (dy * dy);
        var radius = dial.Width / 2;
        if (distanceSquared > radius * radius)
        {
            return null;
        }

        var center = dial.Width * 0.17;
        if (distanceSquared <= center * center)
        {
            return Ack05Control.RollerPress;
        }

        return dx < 0 ? Ack05Control.RollerCounterClockwise : Ack05Control.RollerClockwise;
    }

    private Ack05Control Neighbor(double dx, double dy)
    {
        if (_selected is not { } current || TargetCenter(current) is not { } origin)
        {
            return Ack05Control.K1;
        }

        var best = current;
        var bestScore = double.MaxValue;
        foreach (var candidate in Ack05ConfigurationEditing.BindingControls)
        {
            if (candidate == current || TargetCenter(candidate) is not { } point)
            {
                continue;
            }

            var vx = point.X - origin.X;
            var vy = point.Y - origin.Y;
            var along = (vx * dx) + (vy * dy);
            if (along <= 1)
            {
                continue;
            }

            var across = Math.Abs((vx * dy) - (vy * dx));
            var score = along + (2 * across);
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }

    private (double X, double Y)? TargetCenter(Ack05Control control)
    {
        if (control is Ack05Control.RollerClockwise or Ack05Control.RollerCounterClockwise)
        {
            var frame = DeviceFrame();
            var dial = DialRect(frame);
            var offset = dial.Width * (control == Ack05Control.RollerClockwise ? 0.3 : -0.3);
            return (dial.GetMidX() + offset, dial.GetMidY());
        }

        return TargetRect(control) is { } rect ? (rect.GetMidX(), rect.GetMidY()) : null;
    }

    private Ack05Action ActionFor(Ack05Control control) =>
        _actions.TryGetValue(control, out var action) ? action : Ack05Action.Disabled();

    private string Compact(Ack05Action action) => _scope == Ack05Scope.Windows
        ? Ack05ActionFormatting.CompactAction(action, _profile, keys => Ack05ActionFormatting.PlatformCompactChord(keys, _scope))
        : MacNames.Compact(action, _profile);

    private void DrawKey(Ack05Control control, CGRect rect)
    {
        var bounds = rect.Inset(2, 2);
        var selected = _selected == control;
        var dropping = _dropTarget == control;
        var hot = _hovered == control || dropping;
        var fill = selected ? Theme.Ink : hot ? Theme.KeyHover : Theme.Raised;
        var assigned = IsAssigned(control);
        var stroke = assigned ? NSColor.ControlAccent : selected || dropping ? Theme.Ink : Theme.Border;
        var radius = (nfloat)Math.Max(8, Math.Min(bounds.Width, bounds.Height) / 7);
        Theme.FillStroke(bounds, radius, fill, stroke, assigned ? 3 : selected || dropping ? 2.2f : 1.5f);

        var scale = Math.Min(rect.Width, rect.Height);
        var keySize = Math.Clamp(scale / 3.8, 12, 22);
        var actionSize = Math.Clamp(scale / 9, 9, 11);
        Theme.DrawText(
            control.ToString(),
            new CGRect(rect.X + 2, rect.Y + (rect.Height / 6), rect.Width - 4, rect.Height / 2),
            Theme.Mono((nfloat)keySize),
            selected ? Theme.OnInk : Theme.Ink);
        Theme.DrawText(
            Compact(ActionFor(control)),
            new CGRect(rect.X + 3, rect.Y + (rect.Height * 0.58f), rect.Width - 6, rect.Height * 0.30f),
            Theme.Mono((nfloat)actionSize, bold: true),
            selected ? Theme.OnInkMuted : Theme.Muted);
    }

    private void DrawRoller(CGRect dial)
    {
        Theme.Raised.SetFill();
        var outer = NSBezierPath.FromOvalInRect(dial);
        outer.Fill();
        Theme.Ink.SetStroke();
        outer.LineWidth = 2.4f;
        outer.Stroke();

        var inner = InnerDial(dial);
        var innerPath = NSBezierPath.FromOvalInRect(inner);
        (_hovered == Ack05Control.RollerPress && _selected != Ack05Control.RollerPress
            ? Theme.KeyHover
            : Theme.Surface).SetFill();
        innerPath.Fill();
        var assigned = IsAssigned(Ack05Control.RollerPress);
        (assigned ? NSColor.ControlAccent : Theme.Ink).SetStroke();
        innerPath.LineWidth = assigned ? 3 : 2;
        innerPath.Stroke();

        if (_selected == Ack05Control.RollerPress)
        {
            var ring = NSBezierPath.FromOvalInRect(inner.Inset(2, 2));
            ring.LineWidth = 3;
            Theme.Ink.SetStroke();
            ring.Stroke();
        }

        var press = ActionFor(Ack05Control.RollerPress);
        Theme.DrawText(
            press.Kind == Ack05ActionKind.Disabled ? "PRESS" : Compact(press),
            inner.Inset(4, 0),
            Theme.Mono((nfloat)Math.Clamp(inner.Height / 7, 9, 12), bold: true),
            Theme.Ink);

        DrawDirection(DirectionRect(dial, clockwise: false), "CCW", Ack05Control.RollerCounterClockwise);
        DrawDirection(DirectionRect(dial, clockwise: true), "CW", Ack05Control.RollerClockwise);
    }

    private void DrawDirection(CGRect bounds, string direction, Ack05Control control)
    {
        var selected = _selected == control;
        var radius = (nfloat)Math.Max(5, bounds.Height / 2);
        if (selected)
        {
            Theme.FillStroke(bounds, radius, Theme.Ink, null, 0);
        }
        else if (_hovered == control)
        {
            Theme.FillStroke(bounds, radius, Theme.KeyHover, Theme.Border, 1);
        }

        var action = Compact(ActionFor(control));
        if (bounds.Width < 68 && action != "—")
        {
            direction = control == Ack05Control.RollerClockwise ? "↻" : "↺";
        }
        Theme.DrawText(
            action == "—" ? direction : $"{direction} {action}",
            bounds.Inset(4, 0),
            Theme.Mono((nfloat)Math.Clamp(bounds.Height / 3, 9, 11), bold: true),
            selected ? Theme.OnInk : Theme.Ink);
    }

    private void UpdateAccessibility()
    {
        foreach (var (control, element) in _elements)
        {
            var label = _scope == Ack05Scope.Windows
                ? Ack05ActionFormatting.FullAction(ActionFor(control), _profile, keys => Ack05ActionFormatting.PlatformChord(keys, _scope))
                : MacNames.Full(ActionFor(control), _profile);
            element.AccessibilityLabel = $"{Ack05ActionFormatting.ControlDisplayName(control)}: {label}";
            var index = Array.IndexOf(_members, control);
            if (index >= 0)
            {
                element.AccessibilityLabel += $", combo member {index + 1}";
            }
            element.AccessibilitySelected = _selected == control;
            element.AccessibilityFrameInParentSpace = TargetRect(control) ?? CGRect.Empty;
        }
    }

    private sealed class ControlElement : NSAccessibilityElement
    {
        private readonly WeakReference<DeviceMapView> _owner;
        private readonly Ack05Control _control;

        internal ControlElement(DeviceMapView owner, Ack05Control control)
        {
            _owner = new WeakReference<DeviceMapView>(owner);
            _control = control;
            AccessibilityRole = NSAccessibilityRoles.ButtonRole;
            AccessibilityParent = owner;
        }

        public override bool AccessibilityPerformPress()
        {
            if (!_owner.TryGetTarget(out var owner))
            {
                return false;
            }

            owner.Select(_control);
            return true;
        }
    }
}
