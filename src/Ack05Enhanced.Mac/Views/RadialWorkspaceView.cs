using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using static Ack05Enhanced.Core.Ack05ActionFormatting;
using static Ack05Enhanced.Core.Ack05ConfigurationEditing;

namespace Ack05Enhanced.Mac.Views;

internal sealed class RadialWorkspaceView : FlippedView
{
    private readonly PanelView _definitions = new();
    private readonly PanelView _segments = new() { Fill = Theme.Canvas };
    private readonly PanelView _actions = new();
    private readonly PanelView _library = new();
    private readonly ActionPaletteView _palette = new();
    private readonly NSPopUpButton _picker = new() { Font = Theme.Body };
    private readonly NSPopUpButton _activation = new() { Font = Theme.Body };
    private readonly NSPopUpButton _forward = new() { Font = Theme.Body };
    private readonly NSPopUpButton _backward = new() { Font = Theme.Body };
    private readonly NSPopUpButton _position = new() { Font = Theme.Body };
    private readonly NSPopUpButton _target = new() { Font = Theme.Body };
    private readonly NSSegmentedControl _count = NSSegmentedControl.FromLabels(
        ["4", "6", "8"], NSSegmentSwitchTracking.SelectOne, () => { });
    private readonly NumberField _threshold;
    private readonly NumberField _step;
    private readonly NumberField _wheel;
    private readonly NSButton _new;
    private readonly NSButton _preview;
    private readonly NSButton _editTarget;
    private readonly NSButton[] _rows = new NSButton[8];
    private readonly NSTextField[] _summaries = new NSTextField[8];
    private readonly NSTextField _label = Theme.Label("", Theme.Mono(13, bold: true));
    private readonly NSTextField _output = Theme.Label("", Theme.Body);
    private readonly NSTextField _empty = Theme.WrappingLabel(
        "Choose New to create a shared menu. Select a segment to edit its label and action. " +
        "Selecting a segment here never runs it.", Theme.Body);
    private readonly NSView[] _requiresMenu;
    private Ack05EditorDocument _document = null!;
    private Ack05Profile _profile = null!;
    private Ack05RadialMenuDefinition? _current;
    private Ack05Control[] _held = [];
    private Ack05Control[] _navigation = [];
    private int _index;

    internal NSView FocusTarget => _current is null ? _new : _rows[_index];
    internal event Action<string>? StatusChanged;
    internal event Action<Ack05RadialMenuDefinition, int>? PreviewRequested;
    internal event Action? SelectionChanged;
    internal bool CanPreview { set => _preview.Enabled = value; }

    internal RadialWorkspaceView()
    {
        AddSubview(_definitions);
        AddSubview(_segments);
        AddSubview(_actions);
        AddSubview(_library);
        _library.SetContent(_palette);
        _palette.SelectionChanged += ChooseAction;
        _picker.Activated += (_, _) => SelectMenu(_profile.RadialMenus[(int)_picker.IndexOfSelectedItem], 0);
        _position.AddItems(["Pointer", "Monitor center"]);
        _threshold = new NumberField(Ack05RadialMenuDefinition.MinimumHoldThresholdMs,
            Ack05RadialMenuDefinition.MaximumHoldThresholdMs, 25, "ms", () => Update());
        _step = new NumberField(Ack05RadialMenuDefinition.MinimumNavigationStep,
            Ack05RadialMenuDefinition.MaximumNavigationStep, 1, "pulses", () => Update());
        _wheel = new NumberField(-10, 10, 1, "steps", ChangeWheel);
        _new = Theme.Button("New", Add);
        _preview = Theme.Button("Preview Overlay", () =>
        {
            if (_current is { } menu) PreviewRequested?.Invoke(menu, _index);
        });
        _preview.ToolTip = "Show the selected segment for four seconds with Output OFF. Escape closes the preview.";
        _editTarget = Theme.Button("Change Target…", ChooseTarget);
        _target.Activated += (_, _) => EditSegment(action: Ack05Action.ToggleLayer((int)_target.IndexOfSelectedItem));
        _count.Activated += (_, _) => ResizeSegments();
        _activation.Activated += (_, _) => ChangeInput(0, _held[(int)_activation.IndexOfSelectedItem]);
        _forward.Activated += (_, _) => ChangeInput(1, _navigation[(int)_forward.IndexOfSelectedItem]);
        _backward.Activated += (_, _) => ChangeInput(2, _navigation[(int)_backward.IndexOfSelectedItem]);
        _position.Activated += (_, _) => Update();
        Theme.SetAccessibilityLabel(_picker, "Shared radial menu");
        Theme.SetAccessibilityLabel(_activation, "Activation control");
        Theme.SetAccessibilityLabel(_forward, "Forward control");
        Theme.SetAccessibilityLabel(_backward, "Backward control");
        Theme.SetAccessibilityLabel(_position, "Overlay position");
        Theme.SetAccessibilityLabel(_count, "Segment count");
        Theme.SetAccessibilityLabel(_target, "Toggle layer");
        _threshold.SetAccessibilityLabel("Hold threshold in milliseconds");
        _step.SetAccessibilityLabel("Navigation pulses per step");
        _wheel.SetAccessibilityLabel("Wheel steps");

        static NSTextField Caption(string text) => Theme.Label(text, Theme.Caption, Theme.Muted);
        static NSView Place(PanelView panel, NSView view, int x, int y, int width, int height = 28)
        {
            view.Frame = new CGRect(x, y, width, height);
            panel.AddSubview(view);
            return view;
        }
        Place(_definitions, Caption("SHARED RADIAL MENUS"), 16, 14, 244, 16);
        Place(_definitions, _picker, 14, 34, 248);
        Place(_definitions, _new, 14, 68, 72);
        Place(_segments, Caption("CLOCKWISE SEGMENTS"), 16, 14, 240, 16);
        Place(_segments, _empty, 16, 60, 340, 96);
        Place(_actions, Caption("SELECTED SEGMENT"), 16, 14, 260, 16);
        Place(_actions, _label, 16, 38, 260, 20);
        Place(_actions, _output, 16, 116, 260, 20);
        Place(_actions, _wheel, 16, 144, 180);
        Place(_actions, _target, 14, 144, 264);
        Place(_actions, _editTarget, 14, 144, 264);
        _requiresMenu =
        [
            Place(_definitions, Theme.Button("Rename…", () => Rename(false)), 90, 68, 92),
            Place(_definitions, Theme.Button("Delete", Delete), 186, 68, 76),
            Place(_definitions, Caption("ACTIVATE"), 16, 108, 96, 16),
            Place(_definitions, _activation, 114, 102, 148),
            Place(_definitions, Caption("FORWARD"), 16, 138, 96, 16),
            Place(_definitions, _forward, 114, 132, 148),
            Place(_definitions, Caption("BACKWARD"), 16, 168, 96, 16),
            Place(_definitions, _backward, 114, 162, 148),
            Place(_definitions, Caption("HOLD FOR"), 16, 198, 96, 16),
            Place(_definitions, _threshold, 116, 192, 148),
            Place(_definitions, Caption("PER STEP"), 16, 228, 96, 16),
            Place(_definitions, _step, 116, 222, 148),
            Place(_definitions, Caption("POSITION"), 16, 258, 96, 16),
            Place(_definitions, _position, 114, 252, 148),
            Place(_segments, _count, 0, 8, 152),
            Place(_actions, Theme.Button("Edit Label…", () => Rename(true)), 14, 62, 264),
            Place(_actions, Caption("OUTPUT"), 16, 96, 260, 16),
            Place(_actions, Theme.Button("Capture Shortcut…", Capture), 14, 184, 264),
            Place(_actions, _preview, 14, 216, 264),
            Place(_actions, Theme.WrappingLabel("Preview with Output OFF. No actions run."),
                16, 247, 260, 36),
        ];
        for (var i = 0; i < _rows.Length; i++)
        {
            var index = i;
            _rows[i] = NSButton.CreateRadioButton("", () => SelectSegment(index));
            _summaries[i] = Theme.Label("", Theme.Mono(11), Theme.Muted);
            _summaries[i].Alignment = NSTextAlignment.Right;
            _segments.AddSubview(_rows[i]);
            _segments.AddSubview(_summaries[i]);
        }
    }

    protected override void LayoutChildren()
    {
        var width = (double)Bounds.Width;
        var height = (double)Bounds.Height;
        var top = Math.Max(292, height - Math.Clamp(height * 0.4, 232, 320) - 12);
        _definitions.Frame = new CGRect(0, 0, 276, top);
        _actions.Frame = new CGRect(width - 292, 0, 292, top);
        var middle = Math.Max(0, width - 592);
        _segments.Frame = new CGRect(288, 0, middle, top);
        _count.Frame = new CGRect(middle - 168, 8, 152, 28);
        var spacing = Math.Min(46, (top - 52) / (_current?.Segments.Length ?? 8));
        for (var i = 0; i < _rows.Length; i++)
        {
            var y = 40 + i * spacing + (spacing - 22) / 2;
            _rows[i].Frame = new CGRect(16, y, Math.Max(0, middle * .6 - 20), 22);
            _summaries[i].Frame = new CGRect(middle * .6, y + 3, Math.Max(0, middle * .4 - 16), 16);
        }
        _library.Frame = new CGRect(0, top + 12, width, Math.Max(0, height - top - 12));
    }

    internal void Load(Ack05EditorDocument document, Ack05Profile profile)
    {
        var preferred = document == _document && profile.Id == _profile.Id ? _current?.Id : null;
        _document = document;
        _profile = profile;
        _picker.RemoveAllItems();
        foreach (var menu in profile.RadialMenus) _picker.AddItem($"{menu.Id}  ·  {menu.Name}");
        var reserved = profile.Combos.SelectMany(c => c.Controls).ToHashSet();
        _navigation = BindingControls.Where(c => !reserved.Contains(c)).ToArray();
        _target.RemoveAllItems();
        for (var i = 0; i < profile.Layers.Length; i++)
            _target.AddItem(i == 0 ? "Layer 0 (always active)" : $"Layer {i}");
        _target.Menu!.AutoEnablesItems = false;
        _target.Menu.ItemAt(0)!.Enabled = false;
        var previous = profile.RadialMenus.FirstOrDefault(m => m.Id == preferred);
        SelectMenu(previous ?? profile.RadialMenus.FirstOrDefault(), previous is null ? 0 : _index);
    }

    private void SelectMenu(Ack05RadialMenuDefinition? menu, int index)
    {
        static void Populate(NSPopUpButton button, Ack05Control[] controls, Ack05Control value)
        {
            button.RemoveAllItems();
            button.AddItems(controls.Select(ControlDisplayName).ToArray());
            button.SelectItem(Array.IndexOf(controls, value));
        }
        _current = menu;
        _picker.Enabled = _palette.Enabled = menu is not null;
        _empty.Hidden = menu is not null;
        foreach (var view in _requiresMenu) view.Hidden = menu is null;
        var segments = menu?.Segments ?? [];
        for (var i = 0; i < _rows.Length; i++)
        {
            _rows[i].Hidden = _summaries[i].Hidden = i >= segments.Length;
            if (i >= segments.Length) continue;
            var segment = segments[i];
            _rows[i].Title = $"{i + 1}.  {segment.Label}";
            _summaries[i].StringValue = MacNames.Compact(segment.Action, _profile);
            var description = $"{_rows[i].Title}: {MacNames.Full(segment.Action, _profile)}";
            _rows[i].ToolTip = _summaries[i].ToolTip = description;
            Theme.SetAccessibilityLabel(_rows[i], description);
        }
        if (menu is null)
        {
            _picker.AddItem("No menus");
        }
        else
        {
            _picker.SelectItem(Array.IndexOf(_profile.RadialMenus, menu));
            _held = AvailableRadialActivations(_profile, menu.Id);
            Populate(_activation, _held, menu.ActivationControl);
            Populate(_forward, _navigation, menu.ForwardControl);
            Populate(_backward, _navigation, menu.BackwardControl);
            _threshold.Value = menu.HoldThresholdMs;
            _step.Value = menu.NavigationStep;
            _position.SelectItem((int)menu.Position);
            _count.SelectedSegment = (segments.Length - 4) / 2;
        }
        SelectSegment(Math.Min(index, Math.Max(0, segments.Length - 1)));
        NeedsLayout = true;
    }

    private void SelectSegment(int index)
    {
        SelectionChanged?.Invoke();
        _index = index;
        var segment = _current?.Segments[index];
        for (var i = 0; i < _rows.Length; i++)
            _rows[i].State = segment is not null && i == index ? NSCellStateValue.On : NSCellStateValue.Off;
        var action = segment?.Action ?? Ack05Action.Disabled();
        _label.ToolTip = _label.StringValue = segment is null ? "No segment selected" : $"{index + 1}.  {segment.Label}";
        _output.ToolTip = _output.StringValue = segment is null ? "" : MacNames.Full(action, _profile);
        _palette.LoadAction(action, Ack05Scope.Shared, Ack05ActionUsage.Radial);
        _wheel.Hidden = action.Kind != Ack05ActionKind.MouseWheel;
        _wheel.Value = action.WheelSteps ?? 1;
        _target.Hidden = action.Kind != Ack05ActionKind.ToggleLayer;
        _target.SelectItem(action.TargetLayer ?? 0);
        _editTarget.Hidden = action.Kind != Ack05ActionKind.OpenTarget;
    }

    private void ChangeInput(int role, Ack05Control control)
    {
        if (_current is not { } menu) return;
        Ack05Control[] inputs = [menu.ActivationControl, menu.ForwardControl, menu.BackwardControl];
        // Swap in one edit, so reversing the dial needs no spare control.
        var other = Array.IndexOf(inputs, control);
        if (other >= 0) inputs[other] = inputs[role];
        inputs[role] = control;
        if (!_held.Contains(inputs[0]))
        {
            SelectMenu(menu, _index);
            StatusChanged?.Invoke("Choose another activation first. The displaced input cannot activate this menu.");
            return;
        }
        Update(inputs: inputs);
    }

    private void ResizeSegments()
    {
        if (_current is not { } menu) return;
        var size = 4 + (int)_count.SelectedSegment * 2;
        if (size == menu.Segments.Length) return;
        var segments = Enumerable.Range(0, size)
            .Select(i => i < menu.Segments.Length ? menu.Segments[i] : NewSegment(i)).ToArray();
        Update(segments: segments);
    }

    private void ChooseAction()
    {
        if (_current is not { } menu) return;
        switch (_palette.SelectedKind)
        {
            case Ack05ActionKind.KeyboardChord:
                EditSegment(action: Ack05Action.KeyboardChord(OrderChordKeys(_palette.SelectedKeys)));
                break;
            case null:
            case Ack05ActionKind.Disabled:
                EditSegment(action: Ack05Action.Disabled());
                break;
            case Ack05ActionKind.MouseWheel:
                EditSegment(action: Ack05Action.MouseWheel(1));
                break;
            case Ack05ActionKind.ToggleLayer:
                EditSegment(action: Ack05Action.ToggleLayer(1));
                break;
            case Ack05ActionKind.OpenTarget:
                ChooseTarget();
                break;
            default:
                SelectSegment(_index);
                StatusChanged?.Invoke($"That action cannot be used in {menu.Id}.");
                break;
        }
    }

    private void ChangeWheel()
    {
        if (_current?.Segments[_index].Action.WheelSteps is not { } previous) return;
        var steps = _wheel.Value;
        if (steps == 0) steps = previous > 0 ? -1 : 1;
        EditSegment(action: Ack05Action.MouseWheel(steps));
    }

    private void ChooseTarget()
    {
        if (_current is not { } selected) return;
        var index = _index;
        Sheets.ChooseOpenTarget(Window!, selected.Segments[index].Action.Target, target =>
        {
            if (selected != _current || index != _index) return;
            if (target is null) SelectSegment(index);
            else EditSegment(action: Ack05Action.OpenTarget(target));
        });
    }

    private void Capture()
    {
        if (_current is not { } selected) return;
        var index = _index;
        Sheets.CaptureShortcut(Window!, keys =>
        {
            if (selected == _current && index == _index && keys is { Count: > 0 })
                EditSegment(action: Ack05Action.KeyboardChord(keys.ToArray()));
        });
    }

    private void EditSegment(string? label = null, Ack05Action? action = null)
    {
        if (_current is not { } menu) return;
        var segments = menu.Segments.ToArray();
        var old = segments[_index];
        segments[_index] = new Ack05RadialMenuSegment
        {
            Label = label ?? old.Label,
            Action = action is null ? old.Action : new Ack05Action
            {
                Kind = action.Kind, Keys = action.Keys, Target = action.Target,
                TargetLayer = action.TargetLayer, WheelSteps = action.WheelSteps,
                ExtensionData = old.Action.ExtensionData,
            },
            ExtensionData = old.ExtensionData,
        };
        Update(segments: segments);
    }

    private void Update(string? name = null, Ack05Control[]? inputs = null, Ack05RadialMenuSegment[]? segments = null)
    {
        if (_current is not { } menu) return;
        var updated = new Ack05RadialMenuDefinition
        {
            Id = menu.Id, Name = name ?? menu.Name,
            ActivationControl = inputs?[0] ?? menu.ActivationControl,
            ForwardControl = inputs?[1] ?? menu.ForwardControl,
            BackwardControl = inputs?[2] ?? menu.BackwardControl,
            Position = (Ack05RadialMenuPosition)(int)_position.IndexOfSelectedItem,
            HoldThresholdMs = _threshold.Value, NavigationStep = _step.Value,
            Segments = segments ?? menu.Segments, ExtensionData = menu.ExtensionData,
        };
        Commit(_profile.RadialMenus.Select(m => m == menu ? updated : m).ToArray(),
            $"Updated {menu.Id} on both platforms.");
    }

    private static Ack05RadialMenuSegment NewSegment(int index) => new() { Label = $"Action {index + 1}" };

    private void Add()
    {
        var available = AvailableRadialActivations(_profile);
        if (available.Length == 0)
        {
            StatusChanged?.Invoke("No free activation. Check Combos, Tap & Hold assignments and existing menus.");
            return;
        }
        var ids = _profile.RadialMenus.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = 0;
        while (ids.Contains($"radial{index}")) index++;
        var menu = new Ack05RadialMenuDefinition
        {
            Id = $"radial{index}", Name = "New menu", ActivationControl = available[0],
            Segments = Enumerable.Range(0, 8).Select(NewSegment).ToArray(),
        };
        if (Commit([.. _profile.RadialMenus, menu], $"Created {menu.Id}. Select a segment to edit it."))
            SelectMenu(_profile.RadialMenus.Single(m => m.Id == menu.Id), 0);
    }

    private void Rename(bool segment)
    {
        if (_current is not { } selected) return;
        var index = _index;
        var field = new NSTextField(new CGRect(0, 0, 300, 24))
        {
            StringValue = segment ? selected.Segments[index].Label : selected.Name,
        };
        Theme.SetAccessibilityLabel(field, segment ? "Segment label" : "Menu name");
        var alert = new NSAlert
        {
            MessageText = segment ? $"Label for segment {index + 1} (1–32 characters)" : $"Rename {selected.Id}",
            AccessoryView = field,
        };
        alert.AddButton("Apply");
        alert.AddButton("Cancel");
        alert.Window.InitialFirstResponder = field;
        alert.BeginSheetForResponse(Window!, response =>
        {
            if (response != (nint)(long)NSAlertButtonReturn.First || selected != _current || index != _index) return;
            if (segment) EditSegment(label: field.StringValue.Trim());
            else Update(name: field.StringValue.Trim());
        });
    }

    private void Delete()
    {
        if (_current is { } selected)
            Commit(_profile.RadialMenus.Where(m => m != selected).ToArray(), $"Deleted {selected.Id}. Undo restores it.");
    }

    private bool Commit(Ack05RadialMenuDefinition[] menus, string message)
    {
        var profile = CloneProfileWithRadialMenus(_profile, menus);
        var result = _document.Apply(ReplaceProfile(_document.Configuration, _profile, profile), out var error);
        if (result != Ack05EditResult.Applied) Load(_document, _profile);
        StatusChanged?.Invoke(error ?? (result == Ack05EditResult.Unchanged ? "Menu unchanged." : message));
        return result == Ack05EditResult.Applied;
    }
}
