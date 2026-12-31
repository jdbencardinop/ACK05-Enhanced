using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS;
using static Ack05Enhanced.Core.Ack05ConfigurationEditing;
using static Ack05Enhanced.Core.Ack05OutputEvent;

internal static class PortableProfileTests
{
    private const string Configuration = """
        {
          "schemaVersion": 5, "defaultProfileId": "default",
          "profiles": [
            { "id": "default", "name": "Default", "layers": [
              { "index": 0, "bindings": [
                { "control": "k1", "action": { "kind": "copy" }, "custom": 42,
                  "overrides": { "macos": { "kind": "disabled" },
                                 "windows": { "kind": "keyboardChord", "keys": ["f23"] } } },
                { "control": "rollerClockwise", "action": { "kind": "mouseWheel", "wheelSteps": 2 },
                  "overrides": { "macos": { "kind": "keyboardChord", "keys": ["volumeUp"] } } }
              ] },
              { "index": 1, "bindings": [] }
            ] },
            { "id": "editor", "name": "Editor",
              "applicationMatch": { "processName": "editor.exe", "overrides": { "macos": "Editor App" } },
              "layers": [{ "index": 0, "bindings": [] }, { "index": 1, "bindings": [] }] }
          ]
        }
        """;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Reject(string json)
    {
        try
        {
            Ack05ConfigurationJson.Deserialize(json);
        }
        catch (Ack05ConfigurationException)
        {
            return;
        }
        throw new InvalidOperationException("Invalid override was accepted.");
    }

    internal static void Actions()
    {
        foreach (var (kind, key) in new[]
        {
            (Ack05ActionKind.Copy, Ack05KeyboardKey.C), (Ack05ActionKind.Cut, Ack05KeyboardKey.X),
            (Ack05ActionKind.Paste, Ack05KeyboardKey.V), (Ack05ActionKind.Undo, Ack05KeyboardKey.Z),
        })
        {
            var profile = ReplaceBinding(Ack05Configuration.CreateDefault().Profiles[0], 0,
                Ack05Control.K1, new Ack05Action { Kind = kind });
            foreach (var scope in new[] { Ack05Scope.Windows, Ack05Scope.MacOS })
            {
                var modifier = scope == Ack05Scope.Windows ? Ack05KeyboardKey.LeftControl : Ack05KeyboardKey.LeftWindows;
                var router = new Ack05KeymapLayerRouter(profile, platform: scope);
                var engine = new Ack05ActionEngine(profile, scope);
                var down = router.Route(new(Ack05Control.K1, PhysicalEventType.Down)).SelectMany(engine.Apply);
                Check(down.SequenceEqual([KeyDown(modifier), KeyDown(key)]), $"Wrong {kind} on {scope}.");
                Check(engine.Reset().SequenceEqual([KeyUp(key), KeyUp(modifier)]), "Release order changed.");
            }
        }
    }

    internal static void Routing()
    {
        var config = Ack05ConfigurationJson.Deserialize(Configuration);
        var profile = config.Profiles[0];
        Ack05OutputEvent[] Run(Ack05Scope scope, Ack05Control control, PhysicalEventType type)
        {
            var engine = new Ack05ActionEngine(profile, scope);
            return new Ack05KeymapLayerRouter(profile, platform: scope)
                .Route(new(control, type)).SelectMany(engine.Apply).ToArray();
        }
        Check(Run(Ack05Scope.Windows, Ack05Control.K1, PhysicalEventType.Down)
            .SequenceEqual([KeyDown(Ack05KeyboardKey.F23)]), "Windows override missing.");
        Check(Run(Ack05Scope.MacOS, Ack05Control.K1, PhysicalEventType.Down).Length == 0, "Disabled must not inherit.");
        Check(Run(Ack05Scope.Windows, Ack05Control.RollerClockwise, PhysicalEventType.Pulse)
            .SequenceEqual([MouseWheel(2)]), "Missing override must inherit.");
        Check(Run(Ack05Scope.MacOS, Ack05Control.RollerClockwise, PhysicalEventType.Pulse)
            .SequenceEqual([KeyDown(Ack05KeyboardKey.VolumeUp), KeyUp(Ack05KeyboardKey.VolumeUp)]), "Wrong roller output.");
        Check(MacKeyCodeMap.FindUnsupportedKeys(config).Count == 0, "Windows-only key leaked into Mac warnings.");
        Reject(Configuration.Replace("\"macos\"", "\"macso\""));
        Reject(Configuration.Replace("\"volumeUp\"", "\"notAKey\""));
        Reject(Configuration.Replace("\"kind\": \"keyboardChord\", \"keys\": [\"volumeUp\"]",
            "\"kind\": \"momentaryLayer\", \"targetLayer\": 1"));
        Reject(Configuration.Replace("\"kind\": \"copy\"", "\"kind\": \"copy\", \"keys\": [\"c\"]"));
        Reject(Configuration.Replace("\"kind\": \"disabled\"", "\"kind\": \"disabled\", \"kind\": \"copy\""));
    }

    internal static void Matches()
    {
        var config = Ack05ConfigurationJson.Deserialize(Configuration);
        var mac = new Ack05ProfileSelector(config, Ack05Scope.MacOS);
        var win = new Ack05ProfileSelector(config, Ack05Scope.Windows);
        Check(mac.Select("Editor App").Id == "editor" && mac.Select("editor").Id == "default", "Mac profile mismatch.");
        Check(win.Select("Editor").Id == "editor" && win.Select("Editor App").Id == "default", "Windows profile mismatch.");
        Reject(Configuration.Replace("Editor App", "/Applications/Editor"));
        Reject(Configuration.Replace("\"name\": \"Default\"", """
            "name": "Default", "applicationMatch": { "processName": "editor app.exe" }
            """));
        var updated = UpdateProfileFields(config, config.Profiles[1], "editor", "Renamed", "other.exe", Ack05Scope.Windows);
        var match = updated.Profiles[1].ApplicationMatch!;
        Check(match.ProcessFor(Ack05Scope.Windows) == "other.exe" && match.ProcessFor(Ack05Scope.MacOS) == "Editor App"
            && match.ProcessName == "editor.exe", "Profile edit changed another scope.");
        updated = UpdateProfileFields(updated, updated.Profiles[1], "editor", "Renamed", "", Ack05Scope.MacOS);
        Check(updated.Profiles[1].ApplicationMatch!.ProcessFor(Ack05Scope.MacOS) == "editor.exe", "Match reset failed.");
    }

    internal static void Editing()
    {
        Check(Ack05ActionCatalog.Search("Command", includeMacNames: true).Any(entry => entry.Key == Ack05KeyboardKey.LeftWindows),
            "Could not find the Mac Command key from Windows.");
        Check(Ack05ActionFormatting.PlatformCompactChord([Ack05KeyboardKey.VolumeUp], Ack05Scope.Windows) == "Vol+",
            "Volume label must fit the dial.");
        Check(Ack05ActionFormatting.PlatformChord([Ack05KeyboardKey.Space, Ack05KeyboardKey.LeftWindows], Ack05Scope.MacOS)
            == "Left Command + Space", "Mac chord label has the wrong modifier.");
        var doc = new Ack05EditorDocument(Ack05ConfigurationJson.Deserialize(Configuration));
        Ack05Binding Binding() => FindBinding(doc.Configuration.Profiles[0], 0, Ack05Control.K1)!;
        Check(doc.SetBinding("default", 0, Ack05Control.K1, Ack05Action.MouseWheel(1), out _) == Ack05EditResult.Applied,
            "Shared edit failed.");
        Check(doc.SetBinding("default", 0, Ack05Control.K1, null, out _, Ack05Scope.MacOS) == Ack05EditResult.Applied,
            "Reset failed.");
        Check(Binding().ActionFor(Ack05Scope.MacOS).WheelSteps == 1 && doc.Undo() &&
            Binding().ActionFor(Ack05Scope.MacOS).Kind == Ack05ActionKind.Disabled && doc.Redo(), "Undo/redo lost override.");
        doc = Ack05EditorDocument.FromRecoveryDraft(doc.CreateRecoveryDraft());
        Check(Binding().ActionFor(Ack05Scope.Windows).Keys!.Single() == Ack05KeyboardKey.F23 &&
            Binding().ExtensionData!["custom"].GetInt32() == 42 && Binding().Overrides!.MacOS is null,
            "Recovery lost sibling data.");
        Check(doc.SetBinding("default", 0, Ack05Control.K1, null, out _, Ack05Scope.Windows) == Ack05EditResult.Applied &&
            Binding().Overrides is null, "Last reset must omit overrides.");
        Check(doc.SetBinding("default", 0, Ack05Control.K1, null, out _) == Ack05EditResult.Invalid, "Cleared shared action.");
        var layers = Ack05EditorDocument.CreateDefault();
        Check(layers.SetBinding("default", 0, Ack05Control.K2, Ack05Action.MomentaryLayer(3), out _, Ack05Scope.Windows)
            == Ack05EditResult.Applied && RemoveLastLayer(layers.Configuration.Profiles[0], out _) is null,
            "An override's layer target must survive editing from the other OS.");
    }

    internal static void RadialEditing()
    {
        var doc = new Ack05EditorDocument(Ack05ConfigurationJson.Deserialize(Configuration));
        Ack05Profile Profile() => doc.Configuration.Profiles[0];
        var profile = CloneProfileWithTapHolds(Profile(), [new Ack05TapHoldDefinition { Id = "th0", Name = "Hold" }]);
        profile = CloneProfileWithCombos(profile, profile.ComboDefaults, [new Ack05ComboDefinition
        {
            Id = "combo0", Name = "Combo", Controls = [Ack05Control.K2, Ack05Control.K3], Layers = [1],
        }]);
        Check(doc.Apply(ReplaceProfile(doc.Configuration, Profile(), profile), out _) == Ack05EditResult.Applied &&
            doc.SetBinding("default", 1, Ack05Control.K4, Ack05Action.TapHold("th0"), out _, Ack05Scope.Windows)
                == Ack05EditResult.Applied &&
            doc.SetBinding("default", 0, Ack05Control.K5, Ack05Action.TapHold("th0"), out _, Ack05Scope.MacOS)
                == Ack05EditResult.Applied, "Could not prepare radial reservations.");

        Ack05EditResult SetMenus(params Ack05RadialMenuDefinition[] menus) =>
            doc.Apply(ReplaceProfile(doc.Configuration, Profile(), CloneProfileWithRadialMenus(Profile(), menus)), out _);
        static Ack05RadialMenuDefinition Menu(int count) => new()
        {
            Id = "radial0", Name = "Playback", ActivationControl = Ack05Control.K1,
            Position = Ack05RadialMenuPosition.ActiveMonitorCenter, NavigationStep = 3, HoldThresholdMs = 450,
            Segments = Enumerable.Range(1, count).Select(i => new Ack05RadialMenuSegment
            {
                Label = $"Action {i}", Action = i == 1 ? Ack05Action.MouseWheel(-2) : Ack05Action.Disabled(),
            }).ToArray(),
        };
        Check(SetMenus(Menu(8)) == Ack05EditResult.Applied &&
            AvailableRadialActivations(Profile()) is [Ack05Control.K6, Ack05Control.K7, Ack05Control.K8,
                Ack05Control.K9, Ack05Control.K10, Ack05Control.RollerPress] &&
            AvailableRadialActivations(Profile(), "radial0")[0] == Ack05Control.K1,
            "Activations must skip other menus, combos, pulses and either platform's Tap & Hold bindings.");
        Check(SetMenus(Menu(4)) == Ack05EditResult.Applied && doc.Undo() && Profile().RadialMenus.Single().Segments.Length == 8 &&
            SetMenus(Menu(5)) == Ack05EditResult.Invalid && SetMenus(Menu(8)) == Ack05EditResult.Unchanged &&
            doc.Redo() && Profile().RadialMenus.Single().Segments.Length == 4, "Resize or rejected edit broke history.");
        Check(SetMenus(Menu(6)) == Ack05EditResult.Applied, "Could not resize to six segments.");
        doc = Ack05EditorDocument.FromRecoveryDraft(doc.CreateRecoveryDraft());
        var menu = Profile().RadialMenus.Single();
        var binding = FindBinding(Profile(), 0, Ack05Control.K1)!;
        Check(menu is { Position: Ack05RadialMenuPosition.ActiveMonitorCenter, NavigationStep: 3, HoldThresholdMs: 450 } &&
            menu.Segments.Length == 6 && menu.Segments[0].Action.WheelSteps == -2 &&
            menu.Segments[5].Label == "Action 6" && Profile().Combos.Single().Id == "combo0" &&
            binding.Action.Kind == Ack05ActionKind.Copy && binding.ExtensionData!["custom"].GetInt32() == 42 &&
            binding.ActionFor(Ack05Scope.Windows).Keys!.Single() == Ack05KeyboardKey.F23 &&
            binding.ActionFor(Ack05Scope.MacOS).Kind == Ack05ActionKind.Disabled,
            "Recovery lost menu settings, segments, combos or scoped short-press bindings.");
        Check(SetMenus() == Ack05EditResult.Applied && AvailableRadialActivations(Profile())[0] == Ack05Control.K1 &&
            doc.Undo() && Profile().RadialMenus.Length == 1, "Delete or Undo left stale activation reservations.");
    }

    internal static void ComboEditing()
    {
        var doc = new Ack05EditorDocument(Ack05ConfigurationJson.Deserialize(Configuration));
        Ack05Profile Profile() => doc.Configuration.Profiles[0];
        var radial = CloneProfileWithRadialMenus(Profile(), [new Ack05RadialMenuDefinition
        {
            Id = "menu", Name = "Menu", ActivationControl = Ack05Control.K1,
            ForwardControl = Ack05Control.K2, BackwardControl = Ack05Control.K3,
            Segments = Enumerable.Range(1, 4).Select(i => new Ack05RadialMenuSegment { Label = $"Item {i}" }).ToArray(),
        }]);
        var reserved = CloneProfileWithCombos(radial, radial.ComboDefaults, [new Ack05ComboDefinition
        {
            Id = "existing", Name = "Existing", Controls = [Ack05Control.K5, Ack05Control.K4], Layers = [0],
        }]);
        Check(FindFreeComboPair(reserved, 0) is [Ack05Control.K4, Ack05Control.K6] &&
            FindFreeComboPair(reserved, 1) is [Ack05Control.K4, Ack05Control.K5],
            "New combo reused a radial control or treated an existing pair as ordered or global.");

        Ack05EditResult SetCombos(params Ack05ComboDefinition[] combos)
        {
            var profile = Profile();
            var updated = CloneProfileWithCombos(profile, new Ack05ComboDefaults { TermMs = 60 }, combos);
            return doc.Apply(ReplaceProfile(doc.Configuration, profile, updated), out _);
        }
        static Ack05ComboDefinition Playback(string id, int layer, bool reverse = false) => new()
        {
            Id = id, Name = "Play or pause", Layers = [layer], Ordered = true,
            Controls = reverse ? [Ack05Control.RollerPress, Ack05Control.K1] : [Ack05Control.K1, Ack05Control.RollerPress],
            TermMs = reverse ? 80 : null, Trigger = Ack05ComboTrigger.HoldTogether, HoldTermMs = 250,
            Release = Ack05ComboRelease.AllMembers,
            Action = Ack05Action.KeyboardChord(Ack05KeyboardKey.MediaPlayPause),
        };
        var pair = Playback("combo0", 0);
        Check(SetCombos(pair) == Ack05EditResult.Applied, "Could not add a roller press combo.");
        Check(SetCombos(pair, Playback("combo1", 1, true)) == Ack05EditResult.Applied && doc.Undo(),
            "A pair should be reusable on another layer.");
        Check(SetCombos(pair, Playback("combo1", 0, true)) == Ack05EditResult.Invalid &&
            SetCombos(pair) == Ack05EditResult.Unchanged && doc.Redo(), "Rejected or unchanged edits cleared redo.");
        doc = Ack05EditorDocument.FromRecoveryDraft(doc.CreateRecoveryDraft());
        var profile = Profile();
        var binding = FindBinding(profile, 0, Ack05Control.K1)!;
        Check(profile.ComboDefaults.TermMs == 60 && profile.Combos[0].TermMs is null &&
            profile.Combos[1] is { Ordered: true, TermMs: 80, HoldTermMs: 250, Release: Ack05ComboRelease.AllMembers } &&
            profile.Combos[1].Controls[0] == Ack05Control.RollerPress &&
            binding.ActionFor(Ack05Scope.MacOS).Kind == Ack05ActionKind.Disabled &&
            binding.ActionFor(Ack05Scope.Windows).Keys!.Single() == Ack05KeyboardKey.F23 &&
            binding.Action.Kind == Ack05ActionKind.Copy && binding.ExtensionData!["custom"].GetInt32() == 42,
            "Combo recovery changed timing, order, or individual bindings.");
        Check(SetCombos() == Ack05EditResult.Applied && doc.Undo() && Profile().Combos.Length == 2,
            "Undo did not restore deleted combos.");
    }

    internal static void TapHoldEditing()
    {
        var doc = new Ack05EditorDocument(Ack05ConfigurationJson.Deserialize(Configuration));
        Ack05Profile Profile() => doc.Configuration.Profiles[0];
        Ack05EditResult SetDefinitions(params Ack05TapHoldDefinition[] definitions)
        {
            var profile = Profile();
            return doc.Apply(ReplaceProfile(doc.Configuration, profile, CloneProfileWithTapHolds(profile, definitions)), out _);
        }
        Ack05TapHoldDefinition Playback(int layer, int term) => new()
        {
            Id = "th0", Name = "Playback", TappingTermMs = term,
            InterruptMode = Ack05TapHoldInterruptMode.HoldOnOtherKeyTap,
            OnTap = Ack05Action.KeyboardChord(Ack05KeyboardKey.MediaPlayPause),
            OnHold = Ack05Action.MomentaryLayer(layer),
        };
        var action = Ack05Action.TapHold("th0");
        Check(SetDefinitions(Playback(1, 250)) == Ack05EditResult.Applied, "Definition creation failed.");
        Check(doc.SetBinding("default", 0, Ack05Control.K1, action, out _, Ack05Scope.MacOS) == Ack05EditResult.Applied,
            "Mac assignment failed.");
        Check(SetDefinitions() == Ack05EditResult.Invalid, "Deleted a definition used only in an override.");
        Check(SetDefinitions(Playback(0, 300)) == Ack05EditResult.Invalid, "Allowed targeting the override's own layer.");
        Check(doc.SetBinding("default", 0, Ack05Control.RollerClockwise, action, out _) == Ack05EditResult.Invalid,
            "Assigned Tap & Hold to a pulse.");
        Check(doc.SetBinding("default", 0, Ack05Control.RollerPress, action, out _) == Ack05EditResult.Applied,
            "Roller press did not accept Tap & Hold.");
        Check(SetDefinitions(Playback(1, 300)) == Ack05EditResult.Applied && doc.Undo() &&
            Profile().TapHolds.Single().TappingTermMs == 250 && doc.Redo(), "Definition history was not preserved.");
        doc = Ack05EditorDocument.FromRecoveryDraft(doc.CreateRecoveryDraft());
        var binding = FindBinding(Profile(), 0, Ack05Control.K1)!;
        Check(Profile().TapHolds.Single().TappingTermMs == 300 &&
            binding.ActionFor(Ack05Scope.MacOS).TapHoldId == "th0" && binding.Action.Kind == Ack05ActionKind.Copy &&
            binding.ActionFor(Ack05Scope.Windows).Keys!.Single() == Ack05KeyboardKey.F23 &&
            binding.ExtensionData!["custom"].GetInt32() == 42, "Recovery changed a sibling scope or definition.");
        Check(doc.SetBinding("default", 0, Ack05Control.K1, null, out _, Ack05Scope.MacOS) == Ack05EditResult.Applied &&
            doc.SetBinding("default", 0, Ack05Control.RollerPress, Ack05Action.Disabled(), out _) == Ack05EditResult.Applied &&
            SetDefinitions() == Ack05EditResult.Applied, "Could not remove an unassigned definition.");
    }

    internal static void TapHoldReassignment()
    {
        var doc = new Ack05EditorDocument(Ack05ConfigurationJson.Deserialize("""
            { "schemaVersion": 5, "defaultProfileId": "default", "profiles": [
              { "id": "default", "name": "Default",
                "tapHolds": [ { "id": "th0", "name": "First" }, { "id": "th1", "name": "Second" } ],
                "layers": [ { "index": 0, "bindings": [
                  { "control": "k7", "action": { "kind": "tapHold", "tapHoldId": "th0", "custom": 42 },
                    "overrides": {
                      "windows": { "kind": "tapHold", "tapHoldId": "th0", "custom": 43 },
                      "macos": { "kind": "tapHold", "tapHoldId": "th0", "custom": 44 }
                    } }
                ] }, { "index": 1, "bindings": [] } ] }
            ] }
            """));
        Ack05Binding Binding() => FindBinding(doc.Configuration.Profiles[0], 0, Ack05Control.K7)!;
        Ack05EditResult Assign(Ack05Scope scope, string id) =>
            doc.SetBinding("default", 0, Ack05Control.K7, Ack05Action.TapHold(id), out _, scope);

        var original = doc.CreateRecoveryDraft().DraftJson;
        foreach (var scope in new[] { Ack05Scope.Shared, Ack05Scope.Windows, Ack05Scope.MacOS })
        {
            // WinForms replaces the binding directly; AppKit goes through the document.
            var profile = doc.Configuration.Profiles[0];
            var updated = ReplaceBinding(profile, 0, Ack05Control.K7, Ack05Action.TapHold("th0"), scope);
            Check(Ack05ConfigurationJson.Serialize(ReplaceProfile(doc.Configuration, profile, updated)) == original,
                $"Direct reassignment lost {scope} action fields.");
            Check(Assign(scope, "th0") == Ack05EditResult.Unchanged && !doc.CanUndo && !doc.IsDirty &&
                doc.CreateRecoveryDraft().DraftJson == original, $"Reassignment changed {scope} data or history.");
        }

        var invalid = new Ack05Action { Kind = Ack05ActionKind.TapHold, TapHoldId = "th0", WheelSteps = 1 };
        Check(doc.SetBinding("default", 0, Ack05Control.K7, invalid, out _) == Ack05EditResult.Invalid,
            "A matching ID masked an invalid payload.");
        var replacement = new Ack05Action
        {
            Kind = Ack05ActionKind.TapHold, TapHoldId = "th0", ExtensionData = Binding().Overrides!.Windows!.ExtensionData,
        };
        Check(doc.SetBinding("default", 0, Ack05Control.K7, replacement, out _) == Ack05EditResult.Applied &&
            Binding().Action.ExtensionData!["custom"].GetInt32() == 43 && doc.Undo(),
            "A matching ID blocked an explicit action metadata change.");

        Check(doc.SetBinding("default", 0, Ack05Control.K7, null, out _, Ack05Scope.MacOS) == Ack05EditResult.Applied &&
            Assign(Ack05Scope.MacOS, "th0") == Ack05EditResult.Applied &&
            Binding().Overrides?.MacOS?.TapHoldId == "th0" && doc.Undo() && Binding().Overrides?.MacOS is null,
            "An inherited Tap & Hold must still allow an explicit override.");
        Check(Assign(Ack05Scope.Shared, "th0") == Ack05EditResult.Unchanged && doc.CanRedo,
            "Reassignment cleared redo.");
        Check(Assign(Ack05Scope.Windows, "th1") == Ack05EditResult.Applied &&
            Binding().Overrides?.Windows?.TapHoldId == "th1" && Binding().Action.ExtensionData!["custom"].GetInt32() == 42,
            "Changing the Windows definition failed or modified the shared action.");
    }

    internal static void Migration()
    {
        var legacy = Ack05ConfigurationJson.Deserialize("""
            { "schemaVersion": 4, "profiles": [ { "id": "default", "name": "Default",
              "layers": [ { "index": 0, "bindings": [ { "control": "k1",
                "action": { "kind": "keyboardChord", "keys": ["leftControl", "c"] } } ] },
                { "index": 1, "bindings": [] } ] } ] }
            """);
        var json = Ack05ConfigurationJson.Serialize(legacy);
        Check(legacy.SchemaVersion == 5 && !json.Contains("\"overrides\""), "Unexpected migration.");
        var binding = Ack05ConfigurationJson.Deserialize(json).Profiles[0].Layers[0].Bindings[0];
        Check(binding.Resolve(Ack05Scope.MacOS).Keys![0] == Ack05KeyboardKey.LeftControl, "Rewrote literal Ctrl into Cmd.");
    }
    internal static void OpenTargets()
    {
        // A Windows-only %NAME% target must not depend on the reading computer's environment.
        const string variable = "ACK05_SELFTEST_UNSET_PROFILE";
        var windowsTarget = $"%{variable}%\\Documents";
        var json = Configuration
            .Replace("""{ "kind": "keyboardChord", "keys": ["f23"] }""",
                $$"""{ "kind": "openTarget", "target": "%{{variable}}%\\Documents" }""")
            .Replace("""{ "kind": "disabled" }""", """{ "kind": "openTarget", "target": "/Applications/Music.app" }""");
        Environment.SetEnvironmentVariable(variable, null);
        var binding = FindBinding(Ack05ConfigurationJson.Deserialize(json).Profiles[0], 0, Ack05Control.K1)!;
        Check(binding.Resolve(Ack05Scope.Windows).Target == windowsTarget &&
            binding.Resolve(Ack05Scope.MacOS).Target == "/Applications/Music.app", "Open Target overrides changed.");

        foreach (var target in new[] { "%USERPROFILE%\\Documents", "%ProgramFiles(x86)%\\App\\app.exe",
            "%MY-TOOLS%\\app.exe", "%my.dir%\\x", "%MY VAR%\\x",
            "%HOMEDRIVE%%HOMEPATH%", @"\\server\share", @"C:\Tools", "/Applications/Music.app", "https://example.com" })
        {
            Check(Ack05ConfigurationValidator.IsSupportedOpenTarget(target), $"Rejected {target}.");
        }

        foreach (var target in new[] { "", "/", "Documents", @"Documents\%USERPROFILE%", "%%\\x", "%1X%\\x", "% X%\\x",
            "%A\\B%\\x", "%A/B%\\x", "%A=B%\\x",
            "C:relative", "file:///Applications", "javascript:alert(1)", "%USERPROFILE%\\a\nb" })
        {
            Check(!Ack05ConfigurationValidator.IsSupportedOpenTarget(target), $"Accepted {target}.");
        }
    }
}
