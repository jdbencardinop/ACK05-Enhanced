using Ack05Enhanced.Core;
using Ack05Enhanced.Mac.Views;
using AppKit;
using CoreGraphics;
using Foundation;
using static Ack05Enhanced.Core.Ack05ActionFormatting;
using static Ack05Enhanced.Core.Ack05ConfigurationEditing;

namespace Ack05Enhanced.Mac;

/// <summary>
/// The editor window and its state: current document, profile, layer, control, and the
/// draft action built from the library and inspector. Mirrors the Windows keymap editor.
/// </summary>
internal sealed class EditorWindow
{
    private const string LastPathKey = "LastConfigurationPath";

    private readonly NSWindow _window;
    private readonly WorkbenchView _root = new();
    private readonly DeviceMapView _map = new();
    private readonly InspectorView _inspector = new();
    private readonly ActionPaletteView _palette = new();
    private readonly ProfilesView _profiles = new();
    private readonly TapHoldWorkspaceView _tapHolds = new();
    private readonly ComboWorkspaceView _combos = new();
    private readonly RadialWorkspaceView _radials = new();
    private readonly LiveController _live;
    private Ack05EditorDocument _document;
    private string _workspace = "Keymap";
    private Ack05Scope Scope => (Ack05Scope)(int)_root.EditScope.IndexOfSelectedItem;
    private string? _profileId;
    private int _layer;
    private Ack05Control _control = Ack05Control.K1;
    private Ack05Action? _openTargetDraft;
    private Ack05KeyboardKey[]? _capturedKeyOrder;
    private bool _loading;
    private int _draftGeneration;

    internal EditorWindow(LiveController live, Ack05EditorDocument document)
    {
        _live = live;
        _document = document;
        _window = new WorkbenchWindow(live)
        {
            ContentMinSize = new CGSize(1080, 720),
            FrameAutosaveName = "EditorWindow",
            TabbingMode = NSWindowTabbingMode.Disallowed,
        };
        _window.ReleaseWhenClosed(false);
        _window.DidResignKey += (_, _) => _live.DismissPreview();
        _window.ContentView = _root;
        _window.WindowShouldClose = _ =>
        {
            CloseRequested?.Invoke();
            return false;
        };
        if (!_window.SetFrameUsingName("EditorWindow"))
        {
            _window.Center();
        }

        _root.AddWorkspace("Keymap", new KeymapWorkspaceView(_map, _inspector, _palette));
        _root.AddWorkspace("Tap & Hold", _tapHolds);
        _root.AddWorkspace("Combos", _combos);
        _root.AddWorkspace("Radial Menus", _radials);
        _root.AddWorkspace("Profiles", new SinglePanelWorkspace(_profiles));
        WireEvents();

        _document.Changed += OnDocumentChanged;
        _profileId = _document.Configuration.DefaultProfileId;
        ShowWorkspace("Keymap");
        ReloadAll();
        OnLiveStateChanged(_live.State);
        _window.InitialFirstResponder = _map;
    }

    /// <summary>Raised when the user closes the window; the app decides whether to hide or quit.</summary>
    internal event Action? CloseRequested;

    internal NSWindow Window => _window;

    internal Ack05EditorDocument Document => _document;

    internal bool IsTextEditing => _window.FirstResponder is NSText;

    internal void Show()
    {
        _window.MakeKeyAndOrderFront(null);
        Theme.ActivateApp();
    }

    internal void SetStatus(string message) => _root.Status = message;

    internal void ShowWorkspace(string name)
    {
        _live.DismissPreview();
        _workspace = name;
        _root.ShowWorkspace(name);
        if (name == "Keymap")
        {
            _window.MakeFirstResponder(_map);
        }
        else if (name == "Tap & Hold")
        {
            _tapHolds.Load(_document, CurrentProfile(), _layer, _control, Scope, preferBinding: true);
            _window.MakeFirstResponder(_tapHolds.Map);
        }
        else if (name == "Combos")
        {
            _combos.Load(_document, CurrentProfile(), _layer);
            _window.MakeFirstResponder(_combos.Map);
        }
        else if (name == "Radial Menus")
        {
            _radials.Load(_document, CurrentProfile());
            _window.MakeFirstResponder(_radials.FocusTarget);
        }
    }

    // File commands -------------------------------------------------------------------------

    internal async void NewDefault()
    {
        if (!await ConfirmDiscardAsync("start a new configuration"))
        {
            return;
        }

        ReplaceDocument(Ack05EditorDocument.CreateDefault(), "Started a new default configuration.");
    }

    internal async void Open()
    {
        if (!await ConfirmDiscardAsync("open another configuration"))
        {
            return;
        }

        var panel = NSOpenPanel.OpenPanel;
        panel.Title = "Open ACK05 configuration";
        panel.CanChooseFiles = true;
        panel.CanChooseDirectories = false;
        panel.AllowsMultipleSelection = false;
        panel.AllowedContentTypes = [UniformTypeIdentifiers.UTTypes.Json];
        panel.DirectoryUrl = NSUrl.FromFilename(InitialDirectory());
        panel.BeginSheet(_window, result =>
        {
            if (result == (nint)(long)NSModalResponse.OK && panel.Url?.Path is { } path)
            {
                OpenPath(path);
            }
        });
    }

    internal async void OpenRecent(string path)
    {
        if (await ConfirmDiscardAsync("open another configuration"))
        {
            OpenPath(path);
        }
    }

    internal void OpenPath(string path)
    {
        try
        {
            var document = Ack05EditorDocument.Open(path);
            ReplaceDocument(document, $"Loaded {document.DisplayName}.");
            RememberPath(document.Path);
        }
        catch (Exception exception)
        {
            _ = Alerts.ShowAsync(_window, NSAlertStyle.Critical, "Open failed", exception.Message, "OK");
        }
    }

    internal void Save(bool saveAs)
    {
        if (IsTextEditing && !_window.MakeFirstResponder(null))
        {
            SetStatus("Finish editing the current field before saving.");
            return;
        }

        var errors = _document.Validate();
        if (errors.Count > 0)
        {
            SetStatus(errors[0]);
            _ = Alerts.ShowAsync(_window, NSAlertStyle.Critical, "Invalid configuration", errors[0], "OK");
            return;
        }

        if (saveAs || _document.Path is null)
        {
            var panel = NSSavePanel.SavePanel;
            panel.Title = "Save ACK05 configuration";
            panel.AllowedContentTypes = [UniformTypeIdentifiers.UTTypes.Json];
            panel.NameFieldStringValue = _document.Path is null ? "ack05-config.json" : Path.GetFileName(_document.Path);
            panel.DirectoryUrl = NSUrl.FromFilename(InitialDirectory());
            panel.BeginSheet(_window, result =>
            {
                if (result == (int)NSModalResponse.OK && panel.Url?.Path is { } path)
                {
                    SaveTo(path);
                }
            });
            return;
        }

        if (_document.HasChangedOnDisk)
        {
            _ = SaveChangedOnDiskAsync();
            return;
        }

        SaveTo(null);
    }

    internal void Revert()
    {
        SetStatus(_document.RevertToSaved() ? "Reverted to saved version." : "Already at the saved version.");
    }

    internal void Validate()
    {
        var errors = _document.Validate();
        SetStatus(errors.Count == 0 ? "Configuration is valid." : errors[0]);
    }

    internal void Undo()
    {
        if (_document.Undo())
        {
            SetStatus("Undid the last change.");
        }
    }

    internal void Redo()
    {
        if (_document.Redo())
        {
            SetStatus("Redid the last change.");
        }
    }

    /// <summary>Saves or clears the recovery draft immediately (used on hide and quit).</summary>
    internal void PersistRecoveryDraft()
    {
        Interlocked.Increment(ref _draftGeneration);
        try
        {
            if (_document.IsDirty)
            {
                Ack05RecoveryDraftStore.Save(_document.CreateRecoveryDraft());
            }
            else
            {
                Ack05RecoveryDraftStore.Delete();
            }
        }
        catch (Exception exception)
        {
            SetStatus($"Could not update the recovery draft: {exception.Message}");
        }
    }

    internal void OnLiveStateChanged(Ack05LiveState state)
    {
        _root.SetLive(
            LiveController.StateTitle(state),
            LiveController.StateColor(state),
            $"ACK05 {LiveController.StateDescription(state)}");
        _root.Live.Enabled = !_live.IsBusy;
        _radials.CanPreview = _live.CanPreview;
    }

    // Snapshot support ------------------------------------------------------------------------

    internal void SelectForSnapshot(Ack05Control control, int layer, Ack05Scope scope)
    {
        _root.EditScope.SelectItem((int)scope);
        _layer = layer;
        _control = control;
        ReloadAll();
    }

    internal NSView RootView => _root;

    // Wiring --------------------------------------------------------------------------------

    private void WireEvents()
    {
        _root.WorkspacePicker.Activated += (_, _) =>
            ShowWorkspace(WorkbenchView.Workspaces[(int)Math.Max(0, _root.WorkspacePicker.SelectedSegment)]);
        _root.Live.Activated += async (_, _) => await _live.ToggleAsync(_window, () => _document);
        _root.Undo.Activated += (_, _) => Undo();
        _root.Redo.Activated += (_, _) => Redo();
        _root.Revert.Activated += (_, _) => Revert();
        _root.Save.Activated += (_, _) => Save(saveAs: false);
        AddMoreItem("New Default", NewDefault);
        AddMoreItem("Open…", Open);
        AddMoreItem("Save As…", () => Save(saveAs: true));
        AddMoreItem("Validate", Validate);
        _root.EditScope.Activated += (_, _) =>
        {
            ReloadAll();
            SetStatus($"Editing {Scope.Label()}. Output always uses macOS bindings.");
        };
        _root.UseShared.Activated += (_, _) =>
        {
            if (_document.SetBinding(CurrentProfile().Id, _layer, _control, null, out var error, Scope) == Ack05EditResult.Invalid)
            {
                SetStatus(error!);
                return;
            }
            SetStatus($"{_control} now inherits its shared action on {Scope.Label()}.");
        };

        _root.Profiles.Activated += (_, _) =>
        {
            var index = (int)_root.Profiles.IndexOfSelectedItem;
            if (index >= 0 && index < _document.Configuration.Profiles.Length)
            {
                _profileId = _document.Configuration.Profiles[index].Id;
                ReloadAll();
            }
        };
        _root.AddProfile.Activated += (_, _) => AddProfileCommand();
        _root.Layers.Activated += (_, _) =>
        {
            _layer = (int)Math.Max(0, _root.Layers.SelectedSegment);
            ReloadAll();
        };
        _root.AddLayer.Activated += (_, _) => AddLayerCommand();
        _root.RemoveLayer.Activated += (_, _) => RemoveLayerCommand();

        _combos.StatusChanged += SetStatus;
        _radials.StatusChanged += SetStatus;
        _radials.PreviewRequested += _live.Preview;
        _radials.SelectionChanged += _live.DismissPreview;
        _tapHolds.StatusChanged += SetStatus;
        _tapHolds.Map.ControlSelected += control =>
        {
            _control = control;
            _map.SelectedControl = control;
            LoadSelectedBinding();
            _tapHolds.SelectTarget(control);
        };
        _map.ControlSelected += control =>
        {
            _control = control;
            LoadSelectedBinding();
        };
        _map.ActionDropped += control =>
        {
            var previous = _control;
            _control = control;
            if (!ApplyBinding())
            {
                _control = previous;
                _map.SelectedControl = previous;
            }
            else
            {
                LoadSelectedBinding();
            }
        };
        _palette.SelectionChanged += OnPaletteSelectionChanged;
        _inspector.ParametersChanged += () =>
        {
            UpdateSummary();
            if (!_loading)
            {
                ApplyBinding();
            }
        };
        _inspector.CaptureRequested += () => Sheets.CaptureShortcut(_window, keys =>
        {
            if (keys is { Count: > 0 })
            {
                _capturedKeyOrder = keys.ToArray();
                _palette.SetKeyboardKeys(keys);
            }
        });
        _inspector.EditTargetRequested += () => Sheets.ChooseOpenTarget(_window, _openTargetDraft?.Target, target =>
        {
            if (target is not null)
            {
                _openTargetDraft = Ack05Action.OpenTarget(target);
                ApplyBinding();
            }
        });

        _profiles.UpdateRequested += UpdateProfileCommand;
        _profiles.AddRequested += AddProfileCommand;
        _profiles.DeleteRequested += DeleteProfileCommand;

        _live.StateChanged += OnLiveStateChanged;
        _live.Message += SetStatus;
    }

    private sealed class WorkbenchWindow(LiveController live) : NSWindow(
        new CGRect(0, 0, 1280, 840),
        NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable,
        NSBackingStore.Buffered, false)
    {
        public override void SendEvent(NSEvent e)
        {
            // Only handle Escape delivered to our own editor, never another application's keystrokes.
            if (e.Type == NSEventType.KeyDown && e.KeyCode == 53 && AttachedSheet is null &&
                live.CancelOverlay()) return;
            base.SendEvent(e);
        }
    }

    private void AddMoreItem(string title, Action action)
    {
        var item = new NSMenuItem(title, (_, _) => action());
        _root.More.Menu!.AddItem(item);
    }

    // Document state ------------------------------------------------------------------------

    private void ReplaceDocument(Ack05EditorDocument document, string status)
    {
        _document.Changed -= OnDocumentChanged;
        _document = document;
        _document.Changed += OnDocumentChanged;
        _profileId = document.Configuration.DefaultProfileId;
        _layer = 0;
        _control = Ack05Control.K1;
        ReloadAll();
        ApplyLiveIfRunning();
        PersistRecoveryDraft();
        SetStatus(status);
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        ReloadAll();
        ApplyLiveIfRunning();
        ScheduleRecoveryDraft();
    }

    private void ApplyLiveIfRunning()
    {
        if (_live.ApplyIfRunning(_document) is { } message)
        {
            SetStatus(message);
        }
    }

    private async void ScheduleRecoveryDraft()
    {
        var generation = Interlocked.Increment(ref _draftGeneration);
        if (!_document.IsDirty)
        {
            PersistRecoveryDraft();
            return;
        }

        await Task.Delay(650);
        if (generation == Volatile.Read(ref _draftGeneration))
        {
            PersistRecoveryDraft();
        }
    }

    private Ack05Profile CurrentProfile()
    {
        var configuration = _document.Configuration;
        var profile = _document.FindProfile(_profileId) ??
            _document.FindProfile(configuration.DefaultProfileId) ??
            configuration.Profiles[0];
        _profileId = profile.Id;
        return profile;
    }

    private void ReloadAll()
    {
        var configuration = _document.Configuration;
        var profile = CurrentProfile();
        _layer = Math.Clamp(_layer, 0, profile.Layers.Length - 1);

        _root.Profiles.RemoveAllItems();
        foreach (var item in configuration.Profiles)
        {
            var isDefault = string.Equals(item.Id, configuration.DefaultProfileId, StringComparison.OrdinalIgnoreCase);
            _root.Profiles.AddItem(isDefault ? $"{item.Id}  (default)" : item.Id);
        }

        _root.Profiles.SelectItem(Array.IndexOf(configuration.Profiles, profile));
        _root.SetLayerLabels(profile.Layers.OrderBy(layer => layer.Index).Select(layer => layer.Index.ToString()).ToArray(), _layer);
        _root.AddLayer.Enabled = profile.Layers.Length < Ack05Configuration.MaximumLayerCount;
        _root.RemoveLayer.Enabled = profile.Layers.Length > Ack05Configuration.MinimumLayerCount;
        _root.ContextInfo = profile.ApplicationMatch?.ProcessFor(Scope) is { } process
            ? $"{profile.Name}  •  used when {process} is frontmost"
            : $"{profile.Name}  •  {(IsDefault(profile) ? "default profile" : "no app match")}";

        _map.Load(profile, _layer, Scope);
        _map.SelectedControl = _control;
        LoadSelectedBinding();
        _profiles.Load(profile, IsDefault(profile), configuration.Profiles.Length > 1, Scope);
        if (_workspace == "Tap & Hold")
        {
            _tapHolds.Load(_document, profile, _layer, _control, Scope);
        }
        else if (_workspace == "Combos")
        {
            _combos.Load(_document, profile, _layer);
        }
        else if (_workspace == "Radial Menus")
        {
            _radials.Load(_document, profile);
        }
        RefreshDocumentState();
    }

    private bool IsDefault(Ack05Profile profile) =>
        string.Equals(profile.Id, _document.Configuration.DefaultProfileId, StringComparison.OrdinalIgnoreCase);

    private void RefreshDocumentState()
    {
        var dirty = _document.IsDirty;
        _root.Undo.Enabled = _document.CanUndo;
        _root.Redo.Enabled = _document.CanRedo;
        _root.Revert.Enabled = dirty;
        _root.Save.Title = dirty ? "Save •" : "Save";
        _window.DocumentEdited = dirty;
        _window.Title = $"{_document.DisplayName} — ACK05 Enhanced";
        _window.RepresentedFilename = _document.Path ?? string.Empty;
        _root.DocumentStatus = _document.Path is null
            ? dirty ? "Untitled  •  edited" : "Untitled"
            : $"{_document.DisplayName}  •  {(dirty ? "edited" : "saved")}";
    }

    // Binding editor ------------------------------------------------------------------------

    private void LoadSelectedBinding()
    {
        var profile = CurrentProfile();
        var binding = FindBinding(profile, _layer, _control);
        var action = binding?.ActionFor(Scope) ?? DefaultActionForLayer(_layer);
        _root.UseShared.Enabled = binding?.Overrides?.Get(Scope) is not null;
        _loading = true;
        try
        {
            _palette.Enabled = true;
            _palette.SetPulseOnly(_control is Ack05Control.RollerClockwise or Ack05Control.RollerCounterClockwise);
            _palette.LoadAction(action, Scope);
            _openTargetDraft = action.Kind == Ack05ActionKind.OpenTarget ? action : null;
            _capturedKeyOrder = action.Keys?.ToArray();
            var targetLayer = Math.Clamp(action.TargetLayer ?? Math.Min(1, profile.Layers.Length - 1), 0, profile.Layers.Length - 1);
            _inspector.Load(
                $"Layer {_layer}  •  {binding?.ScopeDescription(Scope) ?? Scope.Label()}",
                ControlDisplayName(_control),
                profile.Layers.Length,
                inspector =>
                {
                    inspector.WheelSteps = Math.Clamp(action.WheelSteps ?? 1, -10, 10);
                    inspector.TargetLayer = targetLayer;
                    inspector.ThresholdMs = Math.Clamp(
                        action.TapHoldThresholdMs ?? Ack05LayerSwitchSettings.DefaultTapHoldThresholdMs,
                        Ack05LayerSwitchSettings.MinimumTapHoldThresholdMs,
                        Ack05LayerSwitchSettings.MaximumTapHoldThresholdMs);
                });
            UpdateEditorFields();
        }
        finally
        {
            _loading = false;
        }
    }

    private void UpdateEditorFields()
    {
        _inspector.ShowFields(_palette.SelectedKind, canCapture: !_palette.HasExclusiveSelection);
        UpdateSummary();
    }

    private void OnPaletteSelectionChanged()
    {
        if (_palette.SelectedKind == Ack05ActionKind.OpenTarget && !_loading)
        {
            var previous = BindingAction(CurrentProfile(), _layer, _control, Scope);
            Sheets.ChooseOpenTarget(
                _window,
                previous.Kind == Ack05ActionKind.OpenTarget ? previous.Target : null,
                target =>
                {
                    if (target is null)
                    {
                        _loading = true;
                        _palette.LoadAction(previous, Scope);
                        _loading = false;
                        UpdateEditorFields();
                        return;
                    }

                    _openTargetDraft = Ack05Action.OpenTarget(target);
                    UpdateEditorFields();
                    ApplyBinding();
                });
            return;
        }

        UpdateEditorFields();
        if (!_loading)
        {
            ApplyBinding();
        }
    }

    /// <summary>Writes the drafted action to the selected key. Returns false when nothing could be applied.</summary>
    private bool ApplyBinding()
    {
        var profile = CurrentProfile();
        var action = BuildDraftAction();
        if (action is null)
        {
            SetStatus("Select at least one action.");
            return false;
        }

        var control = _control;
        var layer = _layer;
        switch (_document.SetBinding(profile.Id, layer, control, action, out var error, Scope))
        {
            case Ack05EditResult.Applied:
                SetStatus($"Applied {DescribeAction(action)} to Layer {layer} {ControlDisplayName(control)}.");
                return true;
            case Ack05EditResult.Unchanged:
                _map.SelectedControl = control;
                UpdateSummary();
                return true;
            default:
                SetStatus(error ?? "The change was not valid.");
                return false;
        }
    }

    private Ack05Action? BuildDraftAction() => _palette.SelectedKind switch
    {
        { } kind when kind.IsPortable() => new Ack05Action { Kind = kind },
        null => null,
        Ack05ActionKind.Disabled => Ack05Action.Disabled(),
        Ack05ActionKind.Transparent => Ack05Action.Transparent(),
        Ack05ActionKind.KeyboardChord => BuildKeyboardDraft(),
        Ack05ActionKind.MouseWheel => Ack05Action.MouseWheel(_inspector.WheelSteps),
        Ack05ActionKind.OpenTarget => _openTargetDraft,
        Ack05ActionKind.MomentaryLayer => Ack05Action.MomentaryLayer(_inspector.TargetLayer),
        Ack05ActionKind.ToggleLayer => Ack05Action.ToggleLayer(_inspector.TargetLayer),
        Ack05ActionKind.TapToggleHoldLayer => Ack05Action.TapToggleHoldLayer(_inspector.TargetLayer, _inspector.ThresholdMs),
        _ => null,
    };

    private Ack05Action BuildKeyboardDraft()
    {
        var selected = _palette.SelectedKeys.ToArray();
        var keys = _capturedKeyOrder is not null &&
            _capturedKeyOrder.Length == selected.Length &&
            _capturedKeyOrder.ToHashSet().SetEquals(selected)
            ? _capturedKeyOrder
            : OrderChordKeys(selected).ToArray();
        _capturedKeyOrder = keys;
        return Ack05Action.KeyboardChord(keys);
    }

    private void UpdateSummary()
    {
        var kind = _palette.SelectedKind;
        var title = ControlDisplayName(_control);
        var target = _inspector.TargetLayer;
        var summary = kind switch
        {
            null => "Select an action",
            Ack05ActionKind.Disabled => "Disabled",
            Ack05ActionKind.Transparent => "Transparent (fall through)",
            Ack05ActionKind.KeyboardChord => $"Keyboard: {PlatformChord(_palette.SelectedKeys, Scope == Ack05Scope.Windows ? Scope : Ack05Scope.MacOS)}",
            Ack05ActionKind.MouseWheel => $"Mouse Wheel: {_inspector.WheelSteps:+#;-#;0}",
            Ack05ActionKind.OpenTarget => DescribeAction(_openTargetDraft ?? BindingAction(CurrentProfile(), _layer, _control, Scope)),
            Ack05ActionKind.MomentaryLayer => $"MO({target})",
            Ack05ActionKind.ToggleLayer => $"TG({target})",
            Ack05ActionKind.TapToggleHoldLayer => $"Tap/Hold Layer {target} · {_inspector.ThresholdMs} ms",
            Ack05ActionKind.TapHold => MacNames.Full(BindingAction(CurrentProfile(), _layer, _control, Scope), CurrentProfile()),
            var other => other.ToString(),
        };
        var hint = kind switch
        {
            { } portable when portable.IsPortable() => "Uses Ctrl on Windows and Command on macOS.",
            Ack05ActionKind.MomentaryLayer => $"Layer {target} is active while {title} is held.",
            Ack05ActionKind.ToggleLayer => $"Each press toggles Layer {target} on or off.",
            Ack05ActionKind.TapToggleHoldLayer => $"Tap toggles Layer {target}; hold uses it momentarily.",
            Ack05ActionKind.TapHold => "Edit this shared definition in Tap & Hold.",
            Ack05ActionKind.Transparent => "Falls through to the next active lower layer.",
            Ack05ActionKind.Disabled => "This key produces no output on the current layer.",
            Ack05ActionKind.KeyboardChord => "The chord is held and released with the physical key.",
            Ack05ActionKind.MouseWheel => "Emits one configured wheel pulse.",
            Ack05ActionKind.OpenTarget => "Opens the configured app, file, folder, or URL once through macOS.",
            _ => "Choose an action from the library below.",
        };
        _inspector.SetSummary(summary ?? string.Empty, hint);
    }

    // Profiles and layers -------------------------------------------------------------------

    private void UpdateProfileCommand(string id, string name, string process)
    {
        var profile = CurrentProfile();
        var updated = UpdateProfileFields(_document.Configuration, profile, id, name, process, Scope);
        var newId = id.Trim();
        var previousId = _profileId;
        _profileId = newId;
        switch (_document.Apply(updated, out var error))
        {
            case Ack05EditResult.Applied:
                SetStatus($"Updated profile {newId}.");
                break;
            case Ack05EditResult.Unchanged:
                _profileId = previousId;
                SetStatus("Profile is unchanged.");
                break;
            default:
                _profileId = previousId;
                SetStatus(error ?? "The profile is not valid.");
                break;
        }
    }

    private void AddProfileCommand()
    {
        var updated = Ack05ConfigurationEditing.AddProfile(_document.Configuration, out var id);
        var previousId = _profileId;
        _profileId = id;
        if (_document.Apply(updated, out var error) == Ack05EditResult.Applied)
        {
            SetStatus($"Added profile {id}.");
            return;
        }

        _profileId = previousId;
        SetStatus(error ?? "Could not add a profile.");
    }

    private async void DeleteProfileCommand()
    {
        var profile = CurrentProfile();
        var response = await Alerts.ShowAsync(
            _window,
            NSAlertStyle.Warning,
            $"Delete profile {profile.Id}?",
            "Its layers, tap-holds, combos, and radial menus are removed. You can undo this.",
            "Delete",
            "Cancel");
        if (response != 0)
        {
            return;
        }

        if (RemoveProfile(_document.Configuration, profile, out var error) is not { } updated)
        {
            SetStatus(error ?? "Keep at least one profile.");
            return;
        }

        _profileId = updated.DefaultProfileId;
        if (_document.Apply(updated, out error) == Ack05EditResult.Applied)
        {
            SetStatus($"Deleted profile {profile.Id}.");
        }
        else
        {
            SetStatus(error ?? "Could not delete the profile.");
        }
    }

    private void AddLayerCommand()
    {
        var profile = CurrentProfile();
        if (Ack05ConfigurationEditing.AddLayer(profile, out var error) is not { } updated)
        {
            SetStatus(error!);
            return;
        }

        var index = profile.Layers.Length;
        _layer = index;
        if (_document.Apply(ReplaceProfile(_document.Configuration, profile, updated), out error) == Ack05EditResult.Applied)
        {
            SetStatus($"Added Layer {index}. Assign MO({index}) or TG({index}) to any key to reach it.");
        }
        else
        {
            SetStatus(error ?? "Could not add a layer.");
        }
    }

    private void RemoveLayerCommand()
    {
        var profile = CurrentProfile();
        if (RemoveLastLayer(profile, out var error) is not { } updated)
        {
            SetStatus(error!);
            return;
        }

        var index = profile.Layers.Length - 1;
        if (_document.Apply(ReplaceProfile(_document.Configuration, profile, updated), out error) == Ack05EditResult.Applied)
        {
            SetStatus($"Removed Layer {index}.");
        }
        else
        {
            SetStatus(error ?? "Could not remove the layer.");
        }
    }

    // Helpers -------------------------------------------------------------------------------

    private async Task<bool> ConfirmDiscardAsync(string verb)
    {
        if (!_document.IsDirty)
        {
            return true;
        }

        var response = await Alerts.ShowAsync(
            _window,
            NSAlertStyle.Warning,
            "Discard unsaved changes?",
            $"Your changes to {_document.DisplayName} are not saved. Discard them and {verb}?",
            "Discard",
            "Cancel");
        return response == 0;
    }

    private async Task SaveChangedOnDiskAsync()
    {
        var response = await Alerts.ShowAsync(
            _window,
            NSAlertStyle.Warning,
            "Configuration changed on disk",
            "The saved configuration changed outside ACK05 Enhanced. Overwrite it, or save a copy?",
            "Overwrite",
            "Save As…",
            "Cancel");
        if (response == 0)
        {
            SaveTo(null);
        }
        else if (response == 1)
        {
            Save(saveAs: true);
        }
    }

    private void SaveTo(string? path)
    {
        try
        {
            _document.Save(path);
            RememberPath(_document.Path);
            PersistRecoveryDraft();
            SetStatus($"Saved {_document.DisplayName}.");
        }
        catch (Exception exception)
        {
            _ = Alerts.ShowAsync(_window, NSAlertStyle.Critical, "Save failed", exception.Message, "OK");
        }
    }

    private string InitialDirectory()
    {
        if (_document.Path is { } path && Path.GetDirectoryName(path) is { } directory && Directory.Exists(directory))
        {
            return directory;
        }

        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Directory.Exists(documents) ? documents : Environment.CurrentDirectory;
    }

    internal static string? LastPath()
    {
        var path = NSUserDefaults.StandardUserDefaults.StringForKey(LastPathKey);
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
    }

    private static void RememberPath(string? path)
    {
        if (path is not null)
        {
            NSUserDefaults.StandardUserDefaults.SetString(path, LastPathKey);
            NSDocumentController.SharedDocumentController.NoteNewRecentDocumentURL(NSUrl.FromFilename(path));
        }
    }
}
