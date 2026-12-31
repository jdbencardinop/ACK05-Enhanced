using Ack05Enhanced.Core;
using AppKit;
using Foundation;
using ObjCRuntime;

namespace Ack05Enhanced.Mac;

/// <summary>
/// App lifecycle: main menu, menu bar status item, recovery draft prompt, and orderly
/// shutdown (persist the draft, then stop output so held keys are released).
/// </summary>
[Register("AppDelegate")]
internal sealed class AppDelegate : NSApplicationDelegate
{
    private readonly string[] _args;
    private LiveController? _live;
    private EditorWindow? _editor;
    private NSStatusItem? _statusItem;
    private NSMenuItem? _statusLine;
    private bool _shutdownStarted;
    private RecentMenuDelegate? _recentDelegate;

    internal AppDelegate(string[] args) => _args = args;

    public override void DidFinishLaunching(NSNotification notification)
    {
        var app = NSApplication.SharedApplication;
        if (SnapshotOptions.TryParse(_args, out var snapshot, out var error))
        {
            Snapshot.Run(snapshot!);
            return;
        }

        if (error is not null)
        {
            Console.Error.WriteLine(error);
            app.Terminate(this);
            return;
        }

        app.ActivationPolicy = NSApplicationActivationPolicy.Regular;
        _live = new LiveController();
        _live.StateChanged += _ => UpdateStatusItem();
        _editor = new EditorWindow(_live, LoadInitialDocument());
        _editor.CloseRequested += OnCloseRequested;
        app.MainMenu = BuildMainMenu();
        BuildStatusItem();
        UpdateStatusItem();
        _editor.Show();
    }

    public override bool ApplicationShouldHandleReopen(NSApplication sender, bool hasVisibleWindows)
    {
        ShowEditor();
        return true;
    }

    public override NSApplicationTerminateReply ApplicationShouldTerminate(NSApplication sender)
    {
        if (_live is null || _shutdownStarted)
        {
            return NSApplicationTerminateReply.Now;
        }

        _shutdownStarted = true;
        _editor?.PersistRecoveryDraft();
        _ = ShutdownAsync(sender);
        return NSApplicationTerminateReply.Later;
    }

    private async Task ShutdownAsync(NSApplication app)
    {
        try
        {
            await _live!.DisposeAsync();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Stopping output failed: {exception.Message}");
        }

        app.ReplyToApplicationShouldTerminate(true);
    }

    private static Ack05EditorDocument LoadInitialDocument()
    {
        var document = Ack05EditorDocument.CreateDefault();
        var path = Environment.GetCommandLineArgs().Skip(1)
            .Where(arg => !arg.StartsWith('-'))
            .Select(CommandLinePath.Resolve)
            .FirstOrDefault(File.Exists)
            ?? EditorWindow.LastPath();
        if (path is not null)
        {
            try
            {
                document = Ack05EditorDocument.Open(path);
            }
            catch (Exception exception)
            {
                ShowLaunchAlert(
                    NSAlertStyle.Warning,
                    "ACK05 configuration load failed",
                    $"Could not open {Path.GetFileName(path)}. A default configuration will be used.\n\n{exception.Message}",
                    "OK");
            }
        }

        var recovery = Ack05RecoveryDraftStore.TryLoad(out var recoveryError);
        if (!string.IsNullOrWhiteSpace(recoveryError))
        {
            ShowLaunchAlert(
                NSAlertStyle.Warning,
                "ACK05 draft recovery",
                $"The recovery draft was damaged and has been quarantined. The saved configuration will be used.\n\n{recoveryError}",
                "OK");
        }
        else if (recovery is not null)
        {
            var source = string.IsNullOrWhiteSpace(recovery.SourcePath)
                ? "an unsaved configuration"
                : Path.GetFileName(recovery.SourcePath);
            var choice = ShowLaunchAlert(
                NSAlertStyle.Informational,
                "Restore working draft?",
                $"A working draft from {recovery.UpdatedAtUtc.ToLocalTime():g} was found for {source}. " +
                "Restore it, or discard it and use the saved configuration.",
                "Restore Draft",
                "Discard");
            if (choice == 0)
            {
                try
                {
                    return Ack05EditorDocument.FromRecoveryDraft(recovery);
                }
                catch (Exception exception)
                {
                    var kept = KeepUnrestoredDraft();
                    var where = kept is null ? string.Empty : $" A copy was kept at {kept}.";
                    ShowLaunchAlert(
                        NSAlertStyle.Warning,
                        "ACK05 draft recovery",
                        $"The draft could not be restored.{where} The saved configuration will be used.\n\n{exception.Message}",
                        "OK");
                    return document;
                }
            }

            Ack05RecoveryDraftStore.Delete();
        }

        return document;
    }

    /// <summary>Moves a draft that failed to restore aside so later autosaves cannot delete it.</summary>
    private static string? KeepUnrestoredDraft()
    {
        try
        {
            var path = Ack05RecoveryDraftStore.PathOnDisk;
            var kept = Path.Combine(
                Path.GetDirectoryName(path) ?? ".",
                $"recovery-draft.unrestored-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.json");
            File.Move(path, kept, overwrite: true);
            return kept;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Could not keep the recovery draft: {exception.Message}");
            return null;
        }
    }

    private static int ShowLaunchAlert(NSAlertStyle style, string message, string informative, params string[] buttons)
    {
        var alert = new NSAlert { AlertStyle = style, MessageText = message, InformativeText = informative };
        foreach (var button in buttons)
        {
            alert.AddButton(button);
        }

        Theme.ActivateApp();
        return (int)(alert.RunModal() - (nint)(long)NSAlertButtonReturn.First);
    }

    private void OnCloseRequested()
    {
        if (_editor is null || _live is null)
        {
            return;
        }

        _editor.PersistRecoveryDraft();
        if (!_live.IsActive)
        {
            NSApplication.SharedApplication.Terminate(this);
            return;
        }

        // Output keeps running from the menu bar, like the Windows tray icon.
        _editor.Window.OrderOut(null);
        NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Accessory;
    }

    private void ShowEditor()
    {
        NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Regular;
        _editor?.Show();
    }

    private async void ToggleOutput()
    {
        if (_live is not null && _editor is not null)
        {
            var editor = _editor;
            await _live.ToggleAsync(editor.Window.IsVisible ? editor.Window : null, () => editor.Document);
        }
    }

    // Menus ---------------------------------------------------------------------------------

    private NSMenu BuildMainMenu()
    {
        var main = new NSMenu();
        var editor = _editor!;

        var app = Submenu(main, "ACK05 Enhanced");
        app.AddItem(new NSMenuItem("About ACK05 Enhanced", new Selector("orderFrontStandardAboutPanel:"), string.Empty));
        app.AddItem(NSMenuItem.SeparatorItem);
        app.AddItem(new NSMenuItem("Hide ACK05 Enhanced", new Selector("hide:"), "h"));
        var hideOthers = new NSMenuItem("Hide Others", new Selector("hideOtherApplications:"), "h")
        {
            KeyEquivalentModifierMask = NSEventModifierMask.CommandKeyMask | NSEventModifierMask.AlternateKeyMask,
        };
        app.AddItem(hideOthers);
        app.AddItem(new NSMenuItem("Show All", new Selector("unhideAllApplications:"), string.Empty));
        app.AddItem(NSMenuItem.SeparatorItem);
        app.AddItem(new NSMenuItem("Quit ACK05 Enhanced", new Selector("terminate:"), "q"));

        var file = Submenu(main, "File");
        file.AddItem(Item("New Default", "n", editor.NewDefault));
        file.AddItem(Item("Open…", "o", editor.Open));
        var recent = Submenu(file, "Open Recent");
        _recentDelegate = new RecentMenuDelegate(menu => PopulateRecent(menu, editor));
        recent.Delegate = _recentDelegate;
        PopulateRecent(recent, editor);
        file.AddItem(NSMenuItem.SeparatorItem);
        file.AddItem(new NSMenuItem("Close", new Selector("performClose:"), "w"));
        file.AddItem(Item("Save", "s", () => editor.Save(saveAs: false)));
        file.AddItem(Item("Save As…", "S", () => editor.Save(saveAs: true)));
        file.AddItem(Item("Revert to Saved", string.Empty, editor.Revert, () => editor.Document.IsDirty));
        file.AddItem(NSMenuItem.SeparatorItem);
        file.AddItem(Item("Validate", string.Empty, editor.Validate));

        var edit = Submenu(main, "Edit");
        edit.AddItem(Item("Undo", "z", () => TextOrDocument("undo:", editor.Undo), () => CanUndoRedo(undo: true)));
        edit.AddItem(Item("Redo", "Z", () => TextOrDocument("redo:", editor.Redo), () => CanUndoRedo(undo: false)));
        edit.AddItem(NSMenuItem.SeparatorItem);
        edit.AddItem(new NSMenuItem("Cut", new Selector("cut:"), "x"));
        edit.AddItem(new NSMenuItem("Copy", new Selector("copy:"), "c"));
        edit.AddItem(new NSMenuItem("Paste", new Selector("paste:"), "v"));
        edit.AddItem(new NSMenuItem("Select All", new Selector("selectAll:"), "a"));

        var view = Submenu(main, "View");
        for (var index = 0; index < Views.WorkbenchView.Workspaces.Length; index++)
        {
            var name = Views.WorkbenchView.Workspaces[index];
            view.AddItem(Item(name, (index + 1).ToString(), () => editor.ShowWorkspace(name)));
        }

        var output = Submenu(main, "Output");
        output.AddItem(new NSMenuItem("Turn Output On", "l", (_, _) => ToggleOutput(), item =>
        {
            item.Title = _live!.IsActive ? "Turn Output Off" : "Turn Output On";
            return !_live.IsBusy;
        }));

        var window = Submenu(main, "Window");
        window.AddItem(new NSMenuItem("Minimize", new Selector("performMiniaturize:"), "m"));
        window.AddItem(new NSMenuItem("Zoom", new Selector("performZoom:"), string.Empty));
        window.AddItem(NSMenuItem.SeparatorItem);
        window.AddItem(Item("Keymap Editor", "0", ShowEditor));
        NSApplication.SharedApplication.WindowsMenu = window;
        return main;
    }

    private static void PopulateRecent(NSMenu menu, EditorWindow editor)
    {
        menu.RemoveAllItems();
        var controller = NSDocumentController.SharedDocumentController;
        foreach (var url in controller.RecentDocumentUrls)
        {
            if (url.Path is { } path)
            {
                menu.AddItem(new NSMenuItem(Path.GetFileName(path), string.Empty, (_, _) => editor.OpenRecent(path))
                {
                    ToolTip = path,
                });
            }
        }

        if (menu.Count > 0)
        {
            menu.AddItem(NSMenuItem.SeparatorItem);
        }

        menu.AddItem(new NSMenuItem("Clear Menu", string.Empty, (_, _) => controller.ClearRecentDocuments(null)));
    }

    private void TextOrDocument(string selector, Action documentAction)
    {
        if (_editor?.IsTextEditing == true)
        {
            NSApplication.SharedApplication.SendAction(new Selector(selector), null, this);
            return;
        }

        documentAction();
    }

    private bool CanUndoRedo(bool undo)
    {
        if (_editor is null)
        {
            return false;
        }

        if (_editor.IsTextEditing)
        {
            var manager = _editor.Window.FirstResponder?.ValueForKey(new NSString("undoManager")) as NSUndoManager;
            return manager is not null && (undo ? manager.CanUndo : manager.CanRedo);
        }

        return undo ? _editor.Document.CanUndo : _editor.Document.CanRedo;
    }

    private static NSMenu Submenu(NSMenu parent, string title)
    {
        var menu = new NSMenu(title);
        parent.AddItem(new NSMenuItem(title) { Submenu = menu });
        return menu;
    }

    private static NSMenuItem Item(string title, string key, Action action, Func<bool>? enabled = null) =>
        enabled is null
            ? new NSMenuItem(title, key, (_, _) => action())
            : new NSMenuItem(title, key, (_, _) => action(), _ => enabled());

    // Status item ---------------------------------------------------------------------------

    private void BuildStatusItem()
    {
        _statusItem = NSStatusBar.SystemStatusBar.CreateStatusItem(NSStatusItemLength.Variable);
        if (_statusItem.Button is { } button)
        {
            var image = NSImage.GetSystemSymbol("dial.medium", "ACK05 Enhanced");
            if (image is not null)
            {
                image.Template = true;
                button.Image = image;
            }
            else
            {
                button.Title = "ACK05";
            }
        }

        var menu = new NSMenu();
        _statusLine = new NSMenuItem("ACK05 output off") { Enabled = false };
        menu.AutoEnablesItems = false;
        menu.AddItem(_statusLine);
        menu.AddItem(new NSMenuItem("Turn Output On", string.Empty, (_, _) => ToggleOutput()));
        menu.AddItem(new NSMenuItem("Cancel Radial Menu", string.Empty, (_, _) => _live?.CancelOverlay()));
        menu.AddItem(NSMenuItem.SeparatorItem);
        menu.AddItem(new NSMenuItem("Open Keymap Editor", string.Empty, (_, _) => ShowEditor()));
        menu.AddItem(NSMenuItem.SeparatorItem);
        menu.AddItem(new NSMenuItem("Quit ACK05 Enhanced", string.Empty, (_, _) => NSApplication.SharedApplication.Terminate(this)));
        _statusItem.Menu = menu;
    }

    private void UpdateStatusItem()
    {
        if (_statusItem?.Menu is not { } menu || _live is null)
        {
            return;
        }

        var description = $"ACK05 {LiveController.StateDescription(_live.State)}";
        _statusLine!.Title = description;
        var toggle = menu.ItemAt(1)!;
        toggle.Title = _live.IsActive ? "Turn Output Off" : "Turn Output On";
        toggle.Enabled = !_live.IsBusy;
        menu.ItemAt(2)!.Enabled = _live.State == Ack05LiveState.Connected;
        if (_statusItem.Button is { } button)
        {
            button.ToolTip = $"ACK05 Enhanced: {LiveController.StateDescription(_live.State)}";
            button.AppearsDisabled = !_live.IsActive;
        }
    }

    private sealed class RecentMenuDelegate(Action<NSMenu> populate) : NSMenuDelegate
    {
        public override void MenuWillOpen(NSMenu menu) => populate(menu);

        public override void MenuWillHighlightItem(NSMenu menu, NSMenuItem item)
        {
        }
    }
}
