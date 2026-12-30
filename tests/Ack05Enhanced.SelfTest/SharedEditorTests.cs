using Ack05Enhanced.Core;

internal static class SharedEditorTests
{
    internal static void ActionCatalog()
    {
        Assert(Ack05ActionCatalog.Categories.Count == 10, "the palette should keep ten categories");
        Assert(Ack05ActionCatalog.Categories[0] == Ack05ActionCatalog.CommonCategory, "Common should be first");

        var media = Ack05ActionCatalog.EntriesFor(Ack05ActionCatalog.MediaCategory)
            .Select(entry => entry.Key)
            .ToHashSet();
        foreach (var key in new[]
                 {
                     Ack05KeyboardKey.VolumeUp,
                     Ack05KeyboardKey.VolumeDown,
                     Ack05KeyboardKey.VolumeMute,
                     Ack05KeyboardKey.MediaPlayPause,
                     Ack05KeyboardKey.MediaNext,
                     Ack05KeyboardKey.MediaPrevious,
                 })
        {
            Assert(media.Contains(key), $"{key} should be in the Media category");
        }

        var everyKey = Ack05ActionCatalog.Categories
            .Where(category => category != Ack05ActionCatalog.CommonCategory)
            .SelectMany(Ack05ActionCatalog.EntriesFor)
            .Where(entry => entry.Key is not null)
            .Select(entry => entry.Key!.Value)
            .ToList();
        Assert(
            everyKey.Count == Enum.GetValues<Ack05KeyboardKey>().Length &&
            everyKey.Distinct().Count() == everyKey.Count,
            "every keyboard key should appear in exactly one non-Common category");

        var volume = Ack05ActionCatalog.Search("volume");
        Assert(
            volume.Select(entry => entry.Key).SequenceEqual(
                [Ack05KeyboardKey.VolumeDown, Ack05KeyboardKey.VolumeUp]),
            "search should find volume keys in catalog order");
        var openTarget = Ack05ActionCatalog.Search("open target");
        Assert(openTarget.Count == 1, "search should remove duplicate entries across categories");
        Assert(Ack05ActionCatalog.EntriesFor("missing")[0].Kind == Ack05ActionKind.Disabled,
            "an unknown category should fall back to Common");

        Assert(Ack05ActionCatalog.CategoryOf(Ack05KeyboardKey.LeftWindows) == Ack05ActionCatalog.ModifiersCategory,
            "Windows/Command keys are modifiers");
        Assert(Ack05ActionCatalog.CategoryOf(Ack05KeyboardKey.F24) == Ack05ActionCatalog.FunctionKeysCategory,
            "F24 is a function key");
        Assert(Ack05ActionCatalog.CategoryOf(Ack05KeyboardKey.NumLock) == Ack05ActionCatalog.NumpadCategory,
            "Num Lock belongs to Numpad");
        Assert(Ack05ActionCatalog.CategoryOf(Ack05KeyboardKey.ArrowLeft) == Ack05ActionCatalog.NavigationCategory,
            "arrows are navigation keys");
        Assert(Ack05ActionCatalog.CategoryOf(Ack05KeyboardKey.Menu) == Ack05ActionCatalog.OtherKeysCategory,
            "Menu is an other key");
        Assert(Ack05ActionCatalog.CategoryOf(Ack05KeyboardKey.A) == Ack05ActionCatalog.NormalKeysCategory,
            "letters are normal keys");

        Assert(Ack05ActionCatalog.CategoryFor(Ack05Action.ToggleLayer(2)) == Ack05ActionCatalog.LayersCategory,
            "layer actions open the Layers category");
        Assert(Ack05ActionCatalog.CategoryFor(Ack05Action.OpenTarget("https://example.com")) ==
               Ack05ActionCatalog.TargetsCategory,
            "Open Target opens the Targets category");
        Assert(Ack05ActionCatalog.CategoryFor(Ack05Action.KeyboardChord(Ack05KeyboardKey.MediaNext)) ==
               Ack05ActionCatalog.MediaCategory,
            "a chord opens the category of its first key");
        Assert(Ack05ActionCatalog.CategoryFor(Ack05Action.MouseWheel(1)) == Ack05ActionCatalog.CommonCategory,
            "other actions open Common");

        Assert(Ack05ActionCatalog.IsBlocked(Ack05ActionKind.MomentaryLayer, Ack05ActionUsage.Binding, pulseOnly: true),
            "roller rotation cannot hold a layer");
        Assert(!Ack05ActionCatalog.IsBlocked(Ack05ActionKind.MouseWheel, Ack05ActionUsage.Binding, pulseOnly: true),
            "roller rotation may scroll");
        Assert(!Ack05ActionCatalog.IsBlocked(null, Ack05ActionUsage.Hold, pulseOnly: false),
            "keyboard entries are never blocked");
        Assert(Ack05ActionCatalog.IsBlocked(Ack05ActionKind.OpenTarget, Ack05ActionUsage.Hold, pulseOnly: false),
            "a hold slot cannot open a target");
        Assert(Ack05ActionCatalog.IsBlocked(Ack05ActionKind.Transparent, Ack05ActionUsage.Radial, pulseOnly: false),
            "a radial segment cannot be transparent");
    }

    internal static void ConfigurationEditing()
    {
        var configuration = Ack05Configuration.CreateDefault();
        var profile = configuration.Profiles[0];
        Assert(
            Ack05ConfigurationEditing.BindingAction(profile, 0, Ack05Control.K1).Kind == Ack05ActionKind.MomentaryLayer,
            "the default K1 binding should be MO(1)");

        var volumeUp = Ack05Action.KeyboardChord(Ack05KeyboardKey.VolumeUp);
        var updated = Ack05ConfigurationEditing.ReplaceBinding(profile, 0, Ack05Control.RollerClockwise, volumeUp);
        Assert(
            ReferenceEquals(
                Ack05ConfigurationEditing.BindingAction(updated, 0, Ack05Control.RollerClockwise),
                volumeUp),
            "ReplaceBinding should set the requested control");
        Assert(
            ReferenceEquals(updated.Layers[1], profile.Layers[1]),
            "ReplaceBinding should keep other layers unchanged");
        Assert(
            Ack05ConfigurationEditing.BindingAction(profile, 0, Ack05Control.RollerClockwise).Kind ==
            Ack05ActionKind.Disabled,
            "ReplaceBinding must not mutate the original profile");

        var replaced = Ack05ConfigurationEditing.ReplaceProfile(configuration, profile, updated);
        Assert(ReferenceEquals(replaced.Profiles[0], updated), "ReplaceProfile should swap the matching profile");
        Assert(ReferenceEquals(configuration.Profiles[0], profile), "ReplaceProfile must not mutate the source");

        var sparse = new Ack05Configuration
        {
            DefaultProfileId = "sparse",
            Profiles =
            [
                new Ack05Profile
                {
                    Id = "sparse",
                    Name = "Sparse",
                    Layers =
                    [
                        new Ack05Layer
                        {
                            Index = 0,
                            Bindings = [new Ack05Binding { Control = Ack05Control.K2, Action = volumeUp }],
                        },
                    ],
                },
            ],
        };
        var normalized = Ack05ConfigurationEditing.Normalize(sparse).Profiles[0];
        Assert(normalized.Layers.Length == Ack05Configuration.DefaultLayerCount,
            "a profile with too few layers should normalize to the default count");
        Assert(normalized.Layers.All(layer => layer.Bindings.Length == 13),
            "every normalized layer should bind all thirteen controls");
        Assert(ReferenceEquals(Ack05ConfigurationEditing.BindingAction(normalized, 0, Ack05Control.K2), volumeUp),
            "normalization should keep existing bindings");
        Assert(Ack05ConfigurationEditing.BindingAction(normalized, 0, Ack05Control.K3).Kind == Ack05ActionKind.Disabled,
            "missing layer-0 bindings should be Disabled");
        Assert(Ack05ConfigurationEditing.BindingAction(normalized, 2, Ack05Control.K3).Kind == Ack05ActionKind.Transparent,
            "missing upper-layer bindings should be Transparent");
        Assert(Ack05ConfigurationValidator.Validate(Ack05ConfigurationEditing.Normalize(sparse)).Count == 0,
            "a normalized configuration should validate");
    }

    internal static void ActionFormatting()
    {
        Assert(Ack05ActionFormatting.DescribeAction(Ack05Action.MouseWheel(-3)) == "Wheel -3", "wheel label");
        Assert(Ack05ActionFormatting.DescribeAction(Ack05Action.MomentaryLayer(2)) == "MO(2)", "MO label");
        Assert(Ack05ActionFormatting.DescribeAction(
                   Ack05Action.KeyboardChord(Ack05KeyboardKey.LeftControl, Ack05KeyboardKey.C)) ==
               "LeftControl + C",
            "chord label");
        Assert(Ack05ActionFormatting.DescribeAction(Ack05Action.OpenTarget("https://example.com/a")) ==
               "Open example.com",
            "URL targets show the host");
        Assert(Ack05ActionFormatting.ControlDisplayName(Ack05Control.RollerCounterClockwise) == "Roller CCW",
            "roller control label");
        Assert(Ack05ActionFormatting.KeyDisplayName(Ack05KeyboardKey.MediaPlayPause) == "Play / Pause",
            "media key label");
        Assert(Ack05ActionFormatting.KeyDisplayName(Ack05KeyboardKey.Digit7) == "7", "digit label");
        Assert(
            Ack05ActionFormatting.OrderChordKeys(
                    [Ack05KeyboardKey.C, Ack05KeyboardKey.LeftShift, Ack05KeyboardKey.LeftControl])
                .SequenceEqual([Ack05KeyboardKey.LeftShift, Ack05KeyboardKey.LeftControl, Ack05KeyboardKey.C]),
            "modifiers should come first and keep their relative order");
    }

    internal static void FileStores()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"ack05-selftest-{Guid.NewGuid():N}");
        var previousOverride = Environment.GetEnvironmentVariable("ACK05_ENHANCED_RECOVERY_PATH");
        try
        {
            var path = Path.Combine(directory, "nested", "config.json");
            var configuration = Ack05Configuration.CreateDefault();
            Ack05ConfigFileStore.SaveAtomic(path, configuration);
            Assert(File.Exists(path), "SaveAtomic should create missing directories");
            Ack05ConfigFileStore.SaveAtomic(path, configuration);
            Assert(File.Exists(path + ".bak"), "a second save should keep a backup");
            Assert(
                Ack05ConfigurationJson.Serialize(Ack05ConfigFileStore.Load(path)) ==
                Ack05ConfigurationJson.Serialize(configuration),
                "a saved configuration should load unchanged");
            Assert(
                Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp").Length == 0,
                "SaveAtomic should not leave temporary files");

            var draftPath = Path.Combine(directory, "drafts", "recovery-draft.json");
            Environment.SetEnvironmentVariable("ACK05_ENHANCED_RECOVERY_PATH", draftPath);
            Assert(Ack05RecoveryDraftStore.PathOnDisk == Path.GetFullPath(draftPath), "the override path should apply");
            var json = Ack05ConfigurationJson.Serialize(configuration);
            Ack05RecoveryDraftStore.Save(new Ack05RecoveryDraft(
                json,
                json,
                path,
                Ack05RecoveryDraftStore.Fingerprint(path),
                DateTimeOffset.UtcNow));
            var loaded = Ack05RecoveryDraftStore.TryLoad(out var error);
            Assert(error is null && loaded?.SourcePath == path, "a saved draft should load");
            Assert(loaded!.SavedFileFingerprint?.Length == 64, "the fingerprint should be a SHA-256 hex string");

            File.WriteAllText(draftPath, "{ not json");
            Assert(Ack05RecoveryDraftStore.TryLoad(out error) is null && error is not null,
                "a corrupt draft should report an error");
            Assert(!File.Exists(draftPath) &&
                   Directory.GetFiles(Path.GetDirectoryName(draftPath)!, "recovery-draft.corrupt-*.json").Length == 1,
                "a corrupt draft should be quarantined");
            Ack05RecoveryDraftStore.Delete();
        }
        finally
        {
            Environment.SetEnvironmentVariable("ACK05_ENHANCED_RECOVERY_PATH", previousOverride);
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    internal static void CompactActionLabels()
    {
        Assert(Ack05ActionFormatting.CompactAction(Ack05Action.Disabled()) == "—", "disabled should be a dash");
        Assert(Ack05ActionFormatting.CompactAction(
                   Ack05Action.KeyboardChord(Ack05KeyboardKey.LeftControl, Ack05KeyboardKey.C)) == "LeftContro…",
            "long chords should truncate to 11 characters");
        Assert(Ack05ActionFormatting.CompactAction(Ack05Action.MouseWheel(-2)) == "Wheel -2", "wheel should be signed");
        Assert(Ack05ActionFormatting.CompactAction(
                   Ack05Action.KeyboardChord(Ack05KeyboardKey.LeftWindows, Ack05KeyboardKey.C),
                   chord: keys => keys.Count == 2 ? "⌘C" : "?") == "⌘C",
            "a host chord formatter should be used");
        Assert(Ack05ActionFormatting.FullAction(Ack05Action.ToggleLayer(2)) == "Toggle Layer 2", "full layer label");

        var profile = new Ack05Profile
        {
            Id = "p",
            Name = "P",
            Layers = Ack05ConfigurationEditing.DefaultLayers(),
            TapHolds =
            [
                new Ack05TapHoldDefinition
                {
                    Id = "esc-ctrl",
                    OnTap = Ack05Action.KeyboardChord(Ack05KeyboardKey.Escape),
                    OnHold = Ack05Action.KeyboardChord(Ack05KeyboardKey.LeftControl),
                },
            ],
        };
        Assert(Ack05ActionFormatting.CompactAction(Ack05Action.TapHold("esc-ctrl"), profile) == "Esc/LCtrl",
            "tap-hold should show both compact slots");
        Assert(Ack05ActionFormatting.CompactAction(Ack05Action.TapHold("missing"), profile) == "TH(missing)",
            "an unknown tap-hold should show its id");
        Assert(Ack05ActionFormatting.FullAction(Ack05Action.TapHold("esc-ctrl"), profile) ==
               "Tap & Hold esc-ctrl: Tap Escape / Hold LeftControl",
            "full tap-hold label");
    }

    internal static void ProfileAndLayerEditing()
    {
        var configuration = Ack05ConfigurationEditing.Normalize(Ack05Configuration.CreateDefault());
        var original = configuration.Profiles[0];

        var added = Ack05ConfigurationEditing.AddProfile(configuration, out var addedId);
        Assert(addedId == "profile-1" && added.Profiles.Length == configuration.Profiles.Length + 1,
            "add profile should append a uniquely named profile");
        Assert(Ack05ConfigurationEditing.UniqueProfileId(added) == "profile-2", "profile ids should not collide");
        Assert(Ack05ConfigurationValidator.Validate(added).Count == 0, "an added profile should be valid");

        var renamed = Ack05ConfigurationEditing.UpdateProfileFields(
            added, added.Profiles[0], " main ", " Main ", " Photoshop ");
        Assert(renamed.DefaultProfileId == "main" && renamed.Profiles[0].Name == "Main" &&
               renamed.Profiles[0].ApplicationMatch?.ProcessName == "Photoshop",
            "renaming the default profile should trim fields and move the default pointer");
        var unmatched = Ack05ConfigurationEditing.UpdateProfileFields(
            renamed, renamed.Profiles[0], "main", "Main", "  ");
        Assert(unmatched.Profiles[0].ApplicationMatch is null, "a blank process should clear the match");

        var removed = Ack05ConfigurationEditing.RemoveProfile(renamed, renamed.Profiles[0], out var removeError);
        Assert(removed is not null && removeError is null && removed.DefaultProfileId == "profile-1",
            "removing the default profile should promote the next one");
        Assert(Ack05ConfigurationEditing.RemoveProfile(removed!, removed!.Profiles[0], out var lastError) is null &&
               lastError is not null,
            "the last profile cannot be removed");

        var withLayer = Ack05ConfigurationEditing.AddLayer(original, out _);
        Assert(withLayer?.Layers.Length == original.Layers.Length + 1, "add layer should append a layer");
        var full = original;
        while (Ack05ConfigurationEditing.AddLayer(full, out _) is { } next)
        {
            full = next;
        }

        Assert(full.Layers.Length == Ack05Configuration.MaximumLayerCount, "layers should stop at the maximum");
        var shrunk = Ack05ConfigurationEditing.RemoveLastLayer(withLayer!, out _);
        Assert(shrunk?.Layers.Length == original.Layers.Length, "remove layer should drop the last layer");

        var lastIndex = withLayer!.Layers.Length - 1;
        var referencing = Ack05ConfigurationEditing.ReplaceBinding(
            withLayer, 0, Ack05Control.K1, Ack05Action.MomentaryLayer(lastIndex));
        Assert(Ack05ConfigurationEditing.RemoveLastLayer(referencing, out var referenceError) is null &&
               referenceError?.Contains("K1", StringComparison.Ordinal) == true,
            "a referenced layer should not be removable");

        var minimal = Ack05ConfigurationEditing.CloneProfileWithLayers(original, original.Layers.Take(2).ToArray());
        Assert(Ack05ConfigurationEditing.RemoveLastLayer(minimal, out _) is null, "keep the minimum layer count");

        var withSwitch = new Ack05Configuration
        {
            SchemaVersion = configuration.SchemaVersion,
            DefaultProfileId = configuration.DefaultProfileId,
            LayerSwitch = new Ack05LayerSwitchSettings(),
            Profiles = configuration.Profiles,
        };
        Assert(Ack05ConfigurationEditing.ReplaceProfile(withSwitch, original, withLayer).LayerSwitch is not null &&
               Ack05ConfigurationEditing.WithDefaultProfile(withSwitch, original.Id).LayerSwitch is not null,
            "profile edits should keep layer switch settings");
    }

    internal static void EditorDocument()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"ack05-doc-{Guid.NewGuid():N}");
        try
        {
            var document = Ack05EditorDocument.CreateDefault();
            var changes = 0;
            document.Changed += (_, _) => changes++;
            Assert(!document.IsDirty && !document.CanUndo && document.DisplayName == "Untitled",
                "a new document should be clean");

            var volumeUp = Ack05Action.KeyboardChord(Ack05KeyboardKey.VolumeUp);
            Assert(
                document.SetBinding("default", 0, Ack05Control.RollerClockwise, volumeUp, out _) ==
                Ack05EditResult.Applied,
                "setting a binding should apply");
            Assert(document.IsDirty && document.CanUndo && changes == 1, "an edit should dirty the document");
            Assert(
                document.SetBinding("default", 0, Ack05Control.RollerClockwise, volumeUp, out _) ==
                Ack05EditResult.Unchanged,
                "an identical edit should be a no-op");
            Assert(changes == 1, "a no-op should not raise Changed");

            Assert(
                document.SetBinding("default", 0, Ack05Control.K2, Ack05Action.MomentaryLayer(9), out var error) ==
                Ack05EditResult.Invalid && error is not null,
                "an invalid edit should be rejected with a message");
            Assert(
                document.SetBinding("missing", 0, Ack05Control.K2, volumeUp, out _) == Ack05EditResult.Invalid,
                "an unknown profile should be rejected");

            Assert(document.Undo() && !document.IsDirty && document.CanRedo, "undo should restore the baseline");
            Assert(document.Redo() && document.IsDirty, "redo should reapply the edit");

            var path = Path.Combine(directory, "config.json");
            document.Save(path);
            Assert(!document.IsDirty && document.Path == path && document.DisplayName == "config.json",
                "save should clean the document and adopt the path");
            Assert(!document.HasChangedOnDisk, "a just-saved file should match its fingerprint");

            var reopened = Ack05EditorDocument.Open(path);
            Assert(
                Ack05ConfigurationEditing.BindingAction(reopened.Configuration.Profiles[0], 0, Ack05Control.RollerClockwise)
                    .Keys?.SequenceEqual([Ack05KeyboardKey.VolumeUp]) == true,
                "a saved binding should reopen");

            document.SetBinding("default", 0, Ack05Control.K3, Ack05Action.MouseWheel(2), out _);
            var draft = document.CreateRecoveryDraft();
            var restored = Ack05EditorDocument.FromRecoveryDraft(draft);
            Assert(restored.IsDirty && restored.Path == path && !restored.CanUndo,
                "a restored draft should keep its dirty state and path");
            Assert(restored.RevertToSaved() && !restored.IsDirty && restored.CanUndo,
                "revert should be an undoable step back to the saved version");
            Assert(!restored.RevertToSaved(), "reverting a clean document should do nothing");

            File.AppendAllText(path, " ");
            Assert(document.HasChangedOnDisk, "an external edit should be detected");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
