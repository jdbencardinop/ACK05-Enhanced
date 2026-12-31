using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using static Ack05Enhanced.Core.Ack05ActionFormatting;
using static Ack05Enhanced.Core.Ack05ConfigurationEditing;

namespace Ack05Enhanced.Mac.Views;

/// <summary>Definitions belong to the profile. Only the assignment is scoped to a platform.</summary>
internal sealed class TapHoldWorkspaceView : FlippedView
{
    private readonly PanelView _definitions = new();
    private readonly PanelView _device = new() { Fill = Theme.Canvas };
    private readonly PanelView _actions = new();
    private readonly PanelView _library = new();
    private readonly ActionPaletteView _palette = new();
    private readonly NSPopUpButton _picker = new() { Font = Theme.Body };
    private readonly NSPopUpButton _interrupt = new() { Font = Theme.Body };
    private readonly NSPopUpButton _layerPicker = new() { Font = Theme.Body };
    private readonly NSSegmentedControl _slot = NSSegmentedControl.FromLabels(
        ["Tap", "Hold"], NSSegmentSwitchTracking.SelectOne, () => { });
    private readonly NSTextField _tap = Theme.Label("", Theme.Body);
    private readonly NSTextField _hold = Theme.Label("", Theme.Body);
    private readonly NSTextField _target = Theme.Label("", Theme.Mono(11), Theme.Muted);
    private readonly NSTextField _usage = Theme.WrappingLabel("", Theme.Mono(11));
    private readonly NSTextField _empty = Theme.WrappingLabel(
        "Create a definition, then choose a Tap action and a Hold action from the library.", Theme.Body);
    private readonly NumberField _term;
    private readonly NumberField _wheel;
    private readonly NSButton _assign;
    private readonly NSButton _editTarget;
    private readonly NSView[] _requiresDefinition;
    private Ack05EditorDocument _document = null!;
    private Ack05Profile _profile = null!;
    private Ack05TapHoldDefinition? _current;
    private Ack05Scope _scope;
    private int _layer;
    private Ack05Control _control;

    internal DeviceMapView Map { get; } = new();
    internal event Action<string>? StatusChanged;
    private bool EditingHold => _slot.SelectedSegment == 1;

    internal TapHoldWorkspaceView()
    {
        AddSubview(_definitions);
        AddSubview(_device);
        AddSubview(_actions);
        AddSubview(_library);
        _library.SetContent(_palette);
        Map.UnregisterDraggedTypes();
        _device.AddSubview(Map);
        _device.AddSubview(_target);
        _assign = Theme.Button("Assign", Assign);
        _device.AddSubview(_assign);

        _term = new NumberField(Ack05LayerSwitchSettings.MinimumTapHoldThresholdMs,
            Ack05LayerSwitchSettings.MaximumTapHoldThresholdMs, 25, "ms", () => Update(term: _term!.Value));
        _wheel = new NumberField(-10, 10, 1, "steps", UpdateWheel);
        _term.SetAccessibilityLabel("Tapping term in milliseconds");
        _wheel.SetAccessibilityLabel("Wheel steps");
        _interrupt.AddItems(["Other key press", "Other key tap", "Timeout only"]);
        _interrupt.Activated += (_, _) => Update(mode: (Ack05TapHoldInterruptMode)(int)_interrupt.IndexOfSelectedItem);
        _picker.Activated += (_, _) => SelectDefinition(_profile.TapHolds[(int)_picker.IndexOfSelectedItem]);
        _slot.SelectedSegment = 0;
        _slot.Activated += (_, _) => LoadSlot();
        _layerPicker.Activated += (_, _) => SetLayerAction((int)_layerPicker.IndexOfSelectedItem);
        _palette.SelectionChanged += ChooseAction;
        _editTarget = Theme.Button("Change Target…", ChooseTarget);
        Theme.SetAccessibilityLabel(_picker, "Shared Tap & Hold definition");
        Theme.SetAccessibilityLabel(_interrupt, "When to start holding");
        Theme.SetAccessibilityLabel(_layerPicker, "Action target layer");
        Theme.SetAccessibilityLabel(_slot, "Edit action");

        static NSTextField Caption(string text) => Theme.Label(text, Theme.Caption, Theme.Muted);
        static T Place<T>(PanelView panel, T view, int x, int y, int width, int height = 28) where T : NSView
        {
            view.Frame = new CGRect(x, y, width, height);
            panel.AddSubview(view);
            return view;
        }

        Place(_definitions, Caption("SHARED DEFINITIONS"), 16, 16, 244, 16);
        Place(_definitions, _picker, 14, 40, 248);
        Place(_definitions, Theme.Button("New", AddDefinition), 14, 76, 72);
        Place(_definitions, _empty, 16, 122, 244, 94);
        Place(_actions, Caption("EDIT ACTION"), 16, 16, 260, 16);
        Place(_actions, _slot, 14, 40, 264);
        Place(_actions, _tap, 16, 84, 260, 20);
        Place(_actions, _hold, 16, 110, 260, 20);
        Place(_actions, _wheel, 16, 146, 190);
        Place(_actions, _layerPicker, 14, 146, 264);
        Place(_actions, _editTarget, 14, 146, 264);
        Place(_actions, _usage, 16, 228, 260, 62);
        _requiresDefinition =
        [
            Place(_definitions, Theme.Button("Rename…", Rename), 90, 76, 92),
            Place(_definitions, Theme.Button("Delete", Delete), 186, 76, 76),
            Place(_definitions, Caption("TAPPING TERM"), 16, 126, 108, 18),
            Place(_definitions, _term, 134, 120, 128),
            Place(_definitions, Caption("START HOLD ON"), 16, 168, 244, 16),
            Place(_definitions, _interrupt, 14, 190, 248),
            Place(_definitions, Theme.WrappingLabel("Edits affect every assignment on both platforms.", Theme.Mono(11)),
                16, 234, 244, 48),
            Place(_actions, Theme.Button("Capture Shortcut…", Capture), 14, 186, 264),
        ];
    }

    protected override void LayoutChildren()
    {
        var width = (double)Bounds.Width;
        var height = (double)Bounds.Height;
        var top = Math.Max(296, height - Math.Clamp(height * 0.4, 232, 320) - 12);
        _definitions.Frame = new CGRect(0, 0, 276, top);
        _actions.Frame = new CGRect(width - 292, 0, 292, top);
        var middle = Math.Max(0, width - 592);
        _device.Frame = new CGRect(288, 0, middle, top);
        Map.Frame = new CGRect(8, 6, Math.Max(0, middle - 16), top - 54);
        _target.Frame = new CGRect(14, top - 34, Math.Max(0, middle - 196), 18);
        _assign.Frame = new CGRect(middle - 176, top - 40, 164, 28);
        _library.Frame = new CGRect(0, top + 12, width, Math.Max(0, height - top - 12));
    }

    internal void Load(Ack05EditorDocument document, Ack05Profile profile, int layer,
        Ack05Control control, Ack05Scope scope, bool preferBinding = false)
    {
        var sameProfile = document == _document && profile.Id == _profile.Id;
        var boundId = BindingAction(profile, layer, control, scope).TapHoldId;
        var preferred = preferBinding || !sameProfile ? boundId : _current?.Id;
        _document = document;
        _profile = profile;
        _scope = scope;
        _layer = layer;
        _control = control;
        Map.Load(profile, layer, scope);
        _picker.RemoveAllItems();
        foreach (var item in profile.TapHolds)
        {
            _picker.AddItem($"{item.Id}  ·  {item.Name}");
        }
        _layerPicker.RemoveAllItems();
        _layerPicker.AddItems(Enumerable.Range(0, profile.Layers.Length).Select(i => $"Layer {i}").ToArray());
        SelectDefinition(profile.TapHolds.FirstOrDefault(d => Matches(d.Id, preferred)) ?? profile.TapHolds.FirstOrDefault());
    }

    private static bool Matches(string id, string? other) => string.Equals(id, other, StringComparison.OrdinalIgnoreCase);

    private void SelectDefinition(Ack05TapHoldDefinition? definition)
    {
        if (definition?.Id != _current?.Id)
        {
            _slot.SelectedSegment = 0;
        }
        _current = definition;
        Map.HighlightDefinition(definition?.Id);
        _picker.Enabled = _slot.Enabled = _palette.Enabled = definition is not null;
        _empty.Hidden = definition is not null;
        foreach (var view in _requiresDefinition)
        {
            view.Hidden = definition is null;
        }
        if (definition is null)
        {
            _picker.AddItem("No definitions");
            _tap.StringValue = _hold.StringValue = _usage.StringValue = "";
        }
        else
        {
            _picker.SelectItem(Array.IndexOf(_profile.TapHolds, definition));
            _term.Value = definition.TappingTermMs;
            _interrupt.SelectItem((int)definition.InterruptMode);
            _tap.ToolTip = _tap.StringValue = $"Tap    {Describe(definition.OnTap)}";
            _hold.ToolTip = _hold.StringValue = $"Hold   {Describe(definition.OnHold)}";
            var uses = _profile.Layers.SelectMany(l => l.Bindings
                .Where(b => b.AnyAction(a => Matches(definition.Id, a.TapHoldId)))
                .Select(b => $"L{l.Index} {ControlDisplayName(b.Control)}")).ToArray();
            _usage.ToolTip = _usage.StringValue = uses.Length == 0
                ? "Not assigned yet. Select a key on the map and click Assign."
                : $"Used across scopes: {string.Join(", ", uses)}";
        }
        SelectTarget(_control);
        LoadSlot();
    }

    private string Describe(Ack05Action action) => _scope == Ack05Scope.Windows
        ? FullAction(action, _profile, keys => PlatformChord(keys, _scope))
        : MacNames.Full(action, _profile);

    internal void SelectTarget(Ack05Control control)
    {
        _control = control;
        Map.SelectedControl = control;
        var name = ControlDisplayName(control);
        var binding = FindBinding(_profile, _layer, control);
        var pulse = control is Ack05Control.RollerClockwise or Ack05Control.RollerCounterClockwise;
        _assign.Enabled = !pulse && _current is not null;
        _assign.Title = pulse ? "Pulse only" : $"Assign to {name}";
        var action = BindingAction(_profile, _layer, control, _scope);
        var scope = binding?.ScopeDescription(_scope) ?? _scope.Label();
        _target.ToolTip = $"{scope}  ·  {Describe(action)}";
        _target.StringValue = action.TapHoldId is { } id ? $"{scope}  ·  {id}" : _target.ToolTip;
    }

    private void LoadSlot()
    {
        var action = (EditingHold ? _current?.OnHold : _current?.OnTap) ?? Ack05Action.Disabled();
        _palette.LoadAction(action, _scope, EditingHold ? Ack05ActionUsage.Hold : Ack05ActionUsage.Tap);
        _tap.TextColor = EditingHold ? Theme.Muted : Theme.Ink;
        _hold.TextColor = EditingHold ? Theme.Ink : Theme.Muted;
        _wheel.Hidden = action.Kind != Ack05ActionKind.MouseWheel;
        _wheel.Value = action.WheelSteps ?? 1;
        _editTarget.Hidden = action.Kind != Ack05ActionKind.OpenTarget;
        _layerPicker.Hidden = action.TargetLayer is null;
        _layerPicker.SelectItem(action.TargetLayer ?? 0);
    }

    private void ChooseAction()
    {
        switch (_palette.SelectedKind)
        {
            case Ack05ActionKind.KeyboardChord:
                SetSlot(Ack05Action.KeyboardChord(OrderChordKeys(_palette.SelectedKeys)));
                break;
            case Ack05ActionKind.Disabled:
            case null:
                SetSlot(Ack05Action.Disabled());
                break;
            case Ack05ActionKind.MouseWheel:
                SetSlot(Ack05Action.MouseWheel(1));
                break;
            case Ack05ActionKind.OpenTarget:
                ChooseTarget();
                break;
            case Ack05ActionKind.MomentaryLayer:
            case Ack05ActionKind.ToggleLayer:
                var target = _profile.Layers.OrderBy(l => l.Index).FirstOrDefault(l => l.Index != _layer &&
                    !l.Bindings.Any(b => b.AnyAction(a => Matches(_current!.Id, a.TapHoldId))));
                SetLayerAction(target?.Index ?? _layer);
                break;
            default:
                LoadSlot();
                StatusChanged?.Invoke("That action cannot be used in this slot.");
                break;
        }
    }

    private void SetLayerAction(int layer) =>
        SetSlot(EditingHold ? Ack05Action.MomentaryLayer(layer) : Ack05Action.ToggleLayer(layer));

    private void UpdateWheel()
    {
        var steps = _wheel.Value;
        if (steps == 0)
        {
            steps = _current?.OnTap.WheelSteps > 0 ? -1 : 1;
        }
        SetSlot(Ack05Action.MouseWheel(steps));
    }

    private void ChooseTarget()
    {
        var selected = _current;
        Sheets.ChooseOpenTarget(Window!, selected?.OnTap.Target, target =>
        {
            if (target is not null && selected == _current && !EditingHold)
            {
                SetSlot(Ack05Action.OpenTarget(target));
            }
            else
            {
                LoadSlot();
            }
        });
    }

    private void Capture()
    {
        var selected = _current;
        var hold = EditingHold;
        Sheets.CaptureShortcut(Window!, keys =>
        {
            if (keys is { Count: > 0 } && selected == _current && hold == EditingHold)
            {
                SetSlot(Ack05Action.KeyboardChord(keys.ToArray()));
            }
        });
    }

    private void SetSlot(Ack05Action action) => Update(tap: EditingHold ? null : action, hold: EditingHold ? action : null);

    private void Update(string? name = null, int? term = null, Ack05TapHoldInterruptMode? mode = null,
        Ack05Action? tap = null, Ack05Action? hold = null)
    {
        if (_current is not { } original) return;
        var updated = new Ack05TapHoldDefinition
        {
            Id = original.Id,
            Name = name ?? original.Name,
            TappingTermMs = term ?? original.TappingTermMs,
            InterruptMode = mode ?? original.InterruptMode,
            OnTap = tap ?? original.OnTap,
            OnHold = hold ?? original.OnHold,
            ExtensionData = original.ExtensionData,
        };
        Commit(_profile.TapHolds.Select(d => d == original ? updated : d).ToArray(), $"Updated {original.Id} in all scopes.");
    }

    private void AddDefinition()
    {
        var ids = _profile.TapHolds.Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = 0;
        while (ids.Contains($"th{index}")) index++;
        var added = new Ack05TapHoldDefinition
        {
            Id = $"th{index}",
            Name = "B / Left Shift",
            OnTap = Ack05Action.KeyboardChord(Ack05KeyboardKey.B),
            OnHold = Ack05Action.KeyboardChord(Ack05KeyboardKey.LeftShift),
        };
        if (Commit([.. _profile.TapHolds, added], $"Created {added.Id}. Choose actions, then assign it to a key."))
        {
            SelectDefinition(_profile.TapHolds.Single(d => d.Id == added.Id));
        }
    }

    private void Rename()
    {
        if (_current is not { } selected) return;
        var field = new NSTextField(new CGRect(0, 0, 300, 24)) { StringValue = selected.Name };
        Theme.SetAccessibilityLabel(field, "Definition name");
        var alert = new NSAlert { MessageText = $"Rename {selected.Id}", AccessoryView = field };
        alert.AddButton("Rename");
        alert.AddButton("Cancel");
        alert.Window.InitialFirstResponder = field;
        alert.BeginSheetForResponse(Window!, response =>
        {
            if (response == (nint)(long)NSAlertButtonReturn.First && selected == _current)
            {
                Update(name: field.StringValue.Trim());
            }
        });
    }

    private void Delete()
    {
        if (_current is not { } selected) return;
        if (_profile.Layers.Any(l => l.Bindings.Any(b => b.AnyAction(a => Matches(selected.Id, a.TapHoldId)))))
        {
            StatusChanged?.Invoke($"Replace all bindings to {selected.Id}, including platform overrides, before deleting it.");
            return;
        }
        Commit(_profile.TapHolds.Where(d => d != selected).ToArray(), $"Deleted {selected.Id}. Undo restores it.");
    }

    private bool Commit(Ack05TapHoldDefinition[] definitions, string message)
    {
        var profile = CloneProfileWithTapHolds(_profile, definitions);
        var result = _document.Apply(ReplaceProfile(_document.Configuration, _profile, profile), out var error);
        if (result != Ack05EditResult.Applied)
        {
            SelectDefinition(_current);
        }
        StatusChanged?.Invoke(error ?? message);
        return result == Ack05EditResult.Applied;
    }

    private void Assign()
    {
        if (_current is not { } selected) return;
        _document.SetBinding(_profile.Id, _layer, _control, Ack05Action.TapHold(selected.Id), out var error, _scope);
        StatusChanged?.Invoke(error ?? $"Assigned {selected.Id} to {ControlDisplayName(_control)} on Layer {_layer} ({_scope.Label()}).");
    }
}
