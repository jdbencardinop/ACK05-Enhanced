using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using static Ack05Enhanced.Core.Ack05ActionFormatting;
using static Ack05Enhanced.Core.Ack05ConfigurationEditing;

namespace Ack05Enhanced.Mac.Views;

/// <summary>Combos are shared by both platforms. The header layer only previews the map and seeds new pairs.</summary>
internal sealed class ComboWorkspaceView : FlippedView
{
    private readonly PanelView _definitions = new();
    private readonly PanelView _device = new() { Fill = Theme.Canvas };
    private readonly PanelView _actions = new();
    private readonly PanelView _library = new();
    private readonly ActionPaletteView _palette = new();
    private readonly NSPopUpButton _picker = new() { Font = Theme.Body };
    private readonly NSPopUpButton _trigger = new() { Font = Theme.Body };
    private readonly NSPopUpButton _release = new() { Font = Theme.Body };
    private readonly NSPopUpButton _target = new() { Font = Theme.Body };
    private readonly NSSegmentedControl _layers = NSSegmentedControl.FromLabels(
        ["0"], NSSegmentSwitchTracking.SelectAny, () => { });
    private readonly NSButton _ordered = NSButton.CreateCheckbox("Require this order", () => { });
    private readonly NSButton _override = NSButton.CreateCheckbox("Custom term", () => { });
    private readonly NumberField _profileTerm;
    private readonly NumberField _term;
    private readonly NumberField _hold;
    private readonly NumberField _wheel;
    private readonly NSButton _editTarget;
    private readonly NSTextField _holdLabel = Caption("HOLD TERM");
    private readonly NSTextField _output = Theme.Label("", Theme.Body);
    private readonly NSTextField _pair = Theme.Label("", Theme.Mono(13, bold: true));
    private readonly NSTextField _hint = Theme.Label("", Theme.Mono(11), Theme.Muted);
    private readonly NSTextField _empty = Theme.WrappingLabel(
        "Click New to create a shared combo on the current layer. Then pick two keys on the map.", Theme.Body);
    private readonly NSView[] _requiresCombo;
    private Ack05EditorDocument _document = null!;
    private Ack05Profile _profile = null!;
    private Ack05ComboDefinition? _current;
    private Ack05Control? _first;
    private int _layer;

    internal DeviceMapView Map { get; } = new();
    internal event Action<string>? StatusChanged;

    private static NSTextField Caption(string text) => Theme.Label(text, Theme.Caption, Theme.Muted);

    internal ComboWorkspaceView()
    {
        AddSubview(_definitions);
        AddSubview(_device);
        AddSubview(_actions);
        AddSubview(_library);
        _library.SetContent(_palette);
        _device.AddSubview(Map);
        _device.AddSubview(_pair);
        _device.AddSubview(_hint);
        _pair.Alignment = _hint.Alignment = NSTextAlignment.Center;
        Map.UnregisterDraggedTypes();
        Map.AccessibilityHelp = "Pick two different keys or roller press. Use arrows to move and Space to pick.";
        Map.MemberPicked += PickMember;
        _picker.Activated += (_, _) => SelectCombo(_profile.Combos[(int)_picker.IndexOfSelectedItem]);
        _trigger.AddItems(["Press", "Tap only", "Hold together"]);
        _release.AddItems(["First member up", "All members up"]);
        _profileTerm = new NumberField(Ack05ComboDefaults.MinimumTermMs, Ack05ComboDefaults.MaximumTermMs,
            5, "ms", ChangeDefault);
        _term = new NumberField(Ack05ComboDefaults.MinimumTermMs, Ack05ComboDefaults.MaximumTermMs,
            5, "ms", () => Update());
        _hold = new NumberField(Ack05ComboDefinition.MinimumHoldTermMs, Ack05ComboDefinition.MaximumHoldTermMs,
            25, "ms", () => Update());
        _wheel = new NumberField(-10, 10, 1, "steps", ChangeWheel);
        _editTarget = Theme.Button("Change Target…", ChooseTarget);
        _target.Activated += (_, _) => SetLayerAction(_current!.Action.Kind, (int)_target.IndexOfSelectedItem);
        _palette.SelectionChanged += ChooseAction;
        foreach (NSControl field in new NSControl[] { _trigger, _release, _ordered, _override, _layers })
        {
            field.Activated += (_, _) => Update();
        }
        Theme.SetAccessibilityLabel(_picker, "Shared combo");
        Theme.SetAccessibilityLabel(_layers, "Active layers");
        Theme.SetAccessibilityLabel(_trigger, "Combo trigger");
        Theme.SetAccessibilityLabel(_release, "Release output");
        Theme.SetAccessibilityLabel(_target, "Output layer");
        _profileTerm.SetAccessibilityLabel("Profile combo term in milliseconds");
        _term.SetAccessibilityLabel("Custom combo term in milliseconds");
        _hold.SetAccessibilityLabel("Hold term in milliseconds");
        _wheel.SetAccessibilityLabel("Wheel steps");

        static NSView Place(PanelView panel, NSView view, int x, int y, int width, int height = 28)
        {
            view.Frame = new CGRect(x, y, width, height);
            panel.AddSubview(view);
            return view;
        }
        Place(_definitions, Caption("SHARED COMBOS"), 16, 14, 244, 16);
        Place(_definitions, _picker, 14, 34, 248);
        Place(_definitions, Theme.Button("New", Add), 14, 68, 72);
        Place(_definitions, Caption("PROFILE TERM"), 16, 112, 110, 16);
        Place(_definitions, _profileTerm, 144, 106, 120);
        Place(_definitions, _empty, 16, 152, 244, 88);
        Place(_actions, Caption("COMBO OUTPUT"), 16, 14, 260, 16);
        Place(_actions, _output, 16, 38, 260, 20);
        Place(_actions, _wheel, 16, 66, 180);
        Place(_actions, _target, 14, 66, 264);
        Place(_actions, _editTarget, 14, 66, 264);
        Place(_actions, _holdLabel, 16, 198, 94, 16);
        Place(_actions, _hold, 116, 192, 154);
        _requiresCombo =
        [
            Place(_definitions, Theme.Button("Rename…", Rename), 90, 68, 92),
            Place(_definitions, Theme.Button("Delete", Delete), 186, 68, 76),
            Place(_definitions, _override, 16, 140, 126),
            Place(_definitions, _term, 144, 140, 120),
            Place(_definitions, _ordered, 16, 174, 244),
            Place(_definitions, Caption("ACTIVE LAYERS"), 16, 214, 244, 16),
            Place(_definitions, _layers, 14, 236, 248),
            Place(_actions, Theme.Button("Capture Shortcut…", Capture), 14, 104, 264),
            Place(_actions, Caption("TRIGGER"), 16, 160, 94, 16),
            Place(_actions, _trigger, 114, 154, 164),
            Place(_actions, Caption("RELEASE"), 16, 236, 94, 16),
            Place(_actions, _release, 114, 230, 164),
        ];
    }

    protected override void LayoutChildren()
    {
        var width = (double)Bounds.Width;
        var height = (double)Bounds.Height;
        var top = Math.Max(288, height - Math.Clamp(height * 0.4, 232, 320) - 12);
        _definitions.Frame = new CGRect(0, 0, 276, top);
        _actions.Frame = new CGRect(width - 292, 0, 292, top);
        var middle = Math.Max(0, width - 592);
        _device.Frame = new CGRect(288, 0, middle, top);
        Map.Frame = new CGRect(8, 6, Math.Max(0, middle - 16), top - 68);
        _pair.Frame = new CGRect(12, top - 54, Math.Max(0, middle - 24), 20);
        _hint.Frame = new CGRect(12, top - 30, Math.Max(0, middle - 24), 18);
        _library.Frame = new CGRect(0, top + 12, width, Math.Max(0, height - top - 12));
    }

    internal void Load(Ack05EditorDocument document, Ack05Profile profile, int layer)
    {
        var preferred = document == _document && profile.Id == _profile.Id ? _current?.Id : null;
        _document = document;
        _profile = profile;
        _layer = layer;
        Map.Load(profile, layer, Ack05Scope.Shared);
        _profileTerm.Value = profile.ComboDefaults.TermMs;
        _picker.RemoveAllItems();
        foreach (var combo in profile.Combos) _picker.AddItem($"{combo.Id}  ·  {combo.Name}");
        _layers.SegmentCount = profile.Layers.Length;
        _target.RemoveAllItems();
        for (var i = 0; i < profile.Layers.Length; i++)
        {
            _layers.SetLabel(i.ToString(), i);
            _layers.SetWidth(26, i);
            _target.AddItem(i == 0 ? "Layer 0 (always active)" : $"Layer {i}");
        }
        _target.Menu!.AutoEnablesItems = false;
        _target.Menu.ItemAt(0)!.Enabled = false;
        SelectCombo(profile.Combos.FirstOrDefault(c => c.Id == preferred) ?? profile.Combos.FirstOrDefault());
    }

    private void SelectCombo(Ack05ComboDefinition? combo)
    {
        _first = null;
        _current = combo;
        _picker.Enabled = _palette.Enabled = combo is not null;
        _empty.Hidden = combo is not null;
        foreach (var view in _requiresCombo) view.Hidden = combo is null;
        Map.HighlightMembers(combo?.Controls ?? []);
        Map.SelectedControl = null;
        _term.Hidden = combo?.TermMs is null;
        _hold.Hidden = _holdLabel.Hidden = combo?.HoldTermMs is null;
        if (combo is null)
        {
            _picker.AddItem("No combos");
            _pair.StringValue = "No combo selected";
            _hint.StringValue = "New combos start on the previewed layer.";
        }
        else
        {
            _picker.SelectItem(Array.IndexOf(_profile.Combos, combo));
            _override.State = combo.TermMs.HasValue ? NSCellStateValue.On : NSCellStateValue.Off;
            _term.Value = combo.TermMs ?? _profile.ComboDefaults.TermMs;
            _ordered.State = combo.Ordered ? NSCellStateValue.On : NSCellStateValue.Off;
            _trigger.SelectItem((int)combo.Trigger);
            _release.SelectItem((int)combo.Release);
            _hold.Value = combo.HoldTermMs ?? Ack05ComboDefinition.DefaultHoldTermMs;
            for (var i = 0; i < _profile.Layers.Length; i++) _layers.SetSelected(combo.Layers.Contains(i), i);
            var pair = string.Join(combo.Ordered ? " → " : " + ", combo.Controls.Select(ControlDisplayName));
            _pair.StringValue = combo.Layers.Contains(_layer) ? pair : $"{pair}  ·  inactive on layer {_layer}";
            _hint.StringValue = "Pick two keys or roller press to change the pair.";
        }
        LoadOutput();
    }

    private void PickMember(Ack05Control control)
    {
        if (_current is null) return;
        if (control is Ack05Control.RollerClockwise or Ack05Control.RollerCounterClockwise)
        {
            StatusChanged?.Invoke("Rotation is pulse-only. Choose a key or roller press.");
            return;
        }
        if (IsRadialControl(_profile, control))
        {
            StatusChanged?.Invoke($"{ControlDisplayName(control)} is reserved by a Radial Menu. Pick another key.");
            return;
        }
        if (_first is not { } first)
        {
            _first = control;
            _hint.StringValue = $"First: {ControlDisplayName(control)}. Pick another key or repeat to cancel.";
            return;
        }
        if (first == control) SelectCombo(_current);
        else Update(controls: [first, control]);
    }

    private void LoadOutput()
    {
        var action = _current?.Action ?? Ack05Action.Disabled();
        _palette.LoadAction(action, Ack05Scope.Shared, Ack05ActionUsage.Combo);
        _output.ToolTip = _output.StringValue = _current is null ? "Create a combo to edit its output." : MacNames.Full(action, _profile);
        _target.Hidden = action.TargetLayer is null;
        _target.SelectItem(action.TargetLayer ?? 0);
        _editTarget.Hidden = action.Kind != Ack05ActionKind.OpenTarget;
        _wheel.Hidden = action.Kind != Ack05ActionKind.MouseWheel;
        _wheel.Value = action.WheelSteps ?? 1;
    }

    private void ChooseAction()
    {
        switch (_palette.SelectedKind)
        {
            case Ack05ActionKind.KeyboardChord:
                Update(action: Ack05Action.KeyboardChord(OrderChordKeys(_palette.SelectedKeys)));
                break;
            case null:
            case Ack05ActionKind.Disabled:
                Update(action: Ack05Action.Disabled());
                break;
            case Ack05ActionKind.MouseWheel:
                Update(action: Ack05Action.MouseWheel(1));
                break;
            case Ack05ActionKind.OpenTarget:
                ChooseTarget();
                break;
            case Ack05ActionKind.MomentaryLayer:
            case Ack05ActionKind.ToggleLayer:
                var combo = _current!;
                var target = combo.Action.TargetLayer is > 0 and var existing
                    ? existing
                    : Enumerable.Range(1, _profile.Layers.Length - 1).FirstOrDefault(i => !combo.Layers.Contains(i), 1);
                SetLayerAction(_palette.SelectedKind.Value, target);
                break;
            default:
                LoadOutput();
                StatusChanged?.Invoke("That action cannot be used as combo output.");
                break;
        }
    }

    private void SetLayerAction(Ack05ActionKind kind, int layer) =>
        Update(action: kind == Ack05ActionKind.MomentaryLayer
            ? Ack05Action.MomentaryLayer(layer) : Ack05Action.ToggleLayer(layer));

    private void ChangeWheel()
    {
        var steps = _wheel.Value;
        if (steps == 0) steps = _current?.Action.WheelSteps > 0 ? -1 : 1;
        Update(action: Ack05Action.MouseWheel(steps));
    }

    private void ChooseTarget()
    {
        if (_current is not { } selected) return;
        Sheets.ChooseOpenTarget(Window!, selected.Action.Target, target =>
        {
            if (target is not null && selected == _current) Update(action: Ack05Action.OpenTarget(target));
            else LoadOutput();
        });
    }

    private void Capture()
    {
        if (_current is not { } selected) return;
        Sheets.CaptureShortcut(Window!, keys =>
        {
            if (keys is { Count: > 0 } && selected == _current)
                Update(action: Ack05Action.KeyboardChord(keys.ToArray()));
        });
    }

    private void ChangeDefault() =>
        Commit(_profile.Combos, $"Profile combo term: {_profileTerm.Value} ms.", new Ack05ComboDefaults
        {
            TermMs = _profileTerm.Value,
            ExtensionData = _profile.ComboDefaults.ExtensionData,
        });

    private void Update(string? name = null, Ack05Control[]? controls = null, Ack05Action? action = null)
    {
        if (_current is not { } original) return;
        var trigger = (Ack05ComboTrigger)(int)_trigger.IndexOfSelectedItem;
        var layers = Enumerable.Range(0, _profile.Layers.Length).Where(i => _layers.IsSelectedForSegment(i)).ToArray();
        var updated = new Ack05ComboDefinition
        {
            Id = original.Id,
            Name = name ?? original.Name,
            Controls = controls ?? original.Controls,
            Layers = layers.SequenceEqual(original.Layers.Order()) ? original.Layers : layers,
            TermMs = _override.State == NSCellStateValue.On ? _term.Value : null,
            Ordered = _ordered.State == NSCellStateValue.On,
            Trigger = trigger,
            HoldTermMs = trigger == Ack05ComboTrigger.Press ? null : _hold.Value,
            Release = (Ack05ComboRelease)(int)_release.IndexOfSelectedItem,
            Action = action is null ? original.Action : new Ack05Action
            {
                Kind = action.Kind, Keys = action.Keys, Target = action.Target,
                WheelSteps = action.WheelSteps, TargetLayer = action.TargetLayer,
                ExtensionData = original.Action.ExtensionData,
            },
            ExtensionData = original.ExtensionData,
        };
        Commit(_profile.Combos.Select(c => c == original ? updated : c).ToArray(),
            $"Updated {original.Id} on both platforms.");
    }

    private void Add()
    {
        var pair = FindFreeComboPair(_profile, _layer);
        if (pair is null)
        {
            StatusChanged?.Invoke($"No free pair on layer {_layer}. Check existing combos and Radial Menu controls.");
            return;
        }
        var ids = _profile.Combos.Select(c => c.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = 0;
        while (ids.Contains($"combo{index}")) index++;
        var added = new Ack05ComboDefinition
        {
            Id = $"combo{index}", Name = "Enter", Controls = pair, Layers = [_layer],
            Action = Ack05Action.KeyboardChord(Ack05KeyboardKey.Enter),
        };
        if (Commit([.. _profile.Combos, added], $"Created {added.Id} on layer {_layer}."))
            SelectCombo(_profile.Combos.Single(c => c.Id == added.Id));
    }

    private void Rename()
    {
        if (_current is not { } selected) return;
        var field = new NSTextField(new CGRect(0, 0, 300, 24)) { StringValue = selected.Name };
        Theme.SetAccessibilityLabel(field, "Combo name");
        var alert = new NSAlert { MessageText = $"Rename {selected.Id}", AccessoryView = field };
        alert.AddButton("Rename");
        alert.AddButton("Cancel");
        alert.Window.InitialFirstResponder = field;
        alert.BeginSheetForResponse(Window!, response =>
        {
            if (response == (nint)(long)NSAlertButtonReturn.First && selected == _current)
                Update(name: field.StringValue.Trim());
        });
    }

    private void Delete()
    {
        if (_current is { } selected)
            Commit(_profile.Combos.Where(c => c != selected).ToArray(), $"Deleted {selected.Id}. Undo restores it.");
    }

    private bool Commit(Ack05ComboDefinition[] combos, string message, Ack05ComboDefaults? defaults = null)
    {
        var profile = CloneProfileWithCombos(_profile, defaults ?? _profile.ComboDefaults, combos);
        var result = _document.Apply(ReplaceProfile(_document.Configuration, _profile, profile), out var error);
        if (result != Ack05EditResult.Applied) Load(_document, _profile, _layer);
        StatusChanged?.Invoke(error ?? (result == Ack05EditResult.Unchanged ? "Combo unchanged." : message));
        return result == Ack05EditResult.Applied;
    }
}
