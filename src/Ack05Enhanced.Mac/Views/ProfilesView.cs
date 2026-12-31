using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using Foundation;

namespace Ack05Enhanced.Mac.Views;

/// <summary>
/// Profile settings: ID, display name, and the foreground app that selects the profile.
/// </summary>
internal sealed class ProfilesView : FlippedView
{
    private const double LabelWidth = 170;

    private readonly NSTextField _title = Theme.Label("Profile Settings", Theme.Mono(20), Theme.Ink);
    private readonly NSTextField _idLabel = Theme.Label("Profile ID", Theme.Mono(12), Theme.Muted);
    private readonly NSTextField _nameLabel = Theme.Label("Display name", Theme.Mono(12), Theme.Muted);
    private readonly NSTextField _processLabel = Theme.Label("Foreground app", Theme.Mono(12), Theme.Muted);
    private readonly NSTextField _id = new();
    private readonly NSTextField _name = new();
    private readonly NSTextField _process = new();
    private readonly NSButton _chooseApp;
    private readonly NSTextField _hint;
    private readonly NSTextField _defaultBadge = Theme.Label(string.Empty, Theme.Caption, Theme.Muted);
    private readonly NSButton _update;
    private readonly NSButton _add;
    private readonly NSButton _delete;

    internal ProfilesView()
    {
        foreach (var field in new[] { _id, _name, _process })
        {
            field.Font = Theme.Body;
        }

        _process.PlaceholderString = "Executable name, e.g. Adobe Photoshop 2026";
        Theme.SetAccessibilityLabel(_id, "Profile ID");
        Theme.SetAccessibilityLabel(_name, "Display name");
        Theme.SetAccessibilityLabel(_process, "Foreground app executable name");
        _chooseApp = Theme.Button("Choose App…", ChooseApp);
        _hint = Theme.WrappingLabel(
            "The executable name follows the editing scope. Clear a Windows or macOS value to use Shared. " +
            "Profile ID and display name always apply to both platforms.",
            Theme.Mono(11));
        _update = Theme.Button("Update profile", () => UpdateRequested?.Invoke(_id.StringValue, _name.StringValue, _process.StringValue));
        _update.KeyEquivalent = "\r";
        _add = Theme.Button("Add profile", () => AddRequested?.Invoke());
        _delete = Theme.Button("Delete", () => DeleteRequested?.Invoke());

        foreach (var view in new NSView[]
                 {
                     _title, _defaultBadge, _idLabel, _id, _nameLabel, _name, _processLabel, _process,
                     _chooseApp, _hint, _update, _add, _delete,
                 })
        {
            AddSubview(view);
        }
    }

    internal event Action<string, string, string>? UpdateRequested;

    internal event Action? AddRequested;

    internal event Action? DeleteRequested;

    internal void Load(Ack05Profile profile, bool isDefault, bool canDelete, Ack05Scope scope)
    {
        _id.StringValue = profile.Id;
        _name.StringValue = profile.Name;
        var match = profile.ApplicationMatch;
        _process.StringValue = (scope == Ack05Scope.Shared ? match?.ProcessName : match?.Overrides?.Get(scope)) ?? string.Empty;
        _process.PlaceholderString = scope == Ack05Scope.Shared ? "Executable name" : $"Shared: {match?.ProcessName ?? "no match"}";
        _chooseApp.Enabled = scope != Ack05Scope.Windows;
        _defaultBadge.StringValue = isDefault ? "DEFAULT PROFILE" : string.Empty;
        _delete.Enabled = canDelete;
    }

    protected override void LayoutChildren()
    {
        var width = Math.Min((double)Bounds.Width, 760);
        var fieldWidth = Math.Max(120, width - LabelWidth);
        _title.Frame = new CGRect(0, 6, width - 160, 30);
        _defaultBadge.Frame = new CGRect(width - 160, 14, 160, 16);
        _defaultBadge.Alignment = NSTextAlignment.Right;

        var y = 58.0;
        foreach (var (label, field) in new[] { (_idLabel, _id), (_nameLabel, _name), (_processLabel, _process) })
        {
            label.Frame = new CGRect(0, y + 3, LabelWidth, 18);
            var trailing = ReferenceEquals(field, _process) ? 128 : 0;
            field.Frame = new CGRect(LabelWidth, y, fieldWidth - trailing, 24);
            y += 44;
        }

        _chooseApp.Frame = new CGRect(LabelWidth + fieldWidth - 120, y - 46, 120, 28);
        var hintHeight = _hint.Cell.CellSizeForBounds(new CGRect(0, 0, fieldWidth, 1000)).Height;
        _hint.Frame = new CGRect(LabelWidth, y, fieldWidth, hintHeight);
        y += hintHeight + 18;
        _update.Frame = new CGRect(LabelWidth, y, 140, 28);
        _add.Frame = new CGRect(LabelWidth + 148, y, 120, 28);
        _delete.Frame = new CGRect(LabelWidth + 276, y, 90, 28);
    }

    private void ChooseApp()
    {
        var panel = NSOpenPanel.OpenPanel;
        panel.Title = "Choose the app that selects this profile";
        panel.CanChooseFiles = true;
        panel.CanChooseDirectories = false;
        panel.AllowsMultipleSelection = false;
        panel.TreatsFilePackagesAsDirectories = false;
        panel.DirectoryUrl = NSUrl.FromFilename("/Applications");
        panel.AllowedContentTypes = [UniformTypeIdentifiers.UTTypes.Application];
        void Complete(nint result)
        {
            if (result != (nint)(long)NSModalResponse.OK || panel.Url?.Path is not { } path)
            {
                return;
            }

            var executable = NSBundle.FromPath(path)?.ExecutablePath;
            if (!string.IsNullOrEmpty(executable))
            {
                _process.StringValue = Path.GetFileName(executable);
            }
        }

        if (Window is { } window)
        {
            panel.BeginSheet(window, Complete);
        }
        else
        {
            Complete(panel.RunModal());
        }
    }
}

/// <summary>Placeholder for workspaces that macOS does not edit yet.</summary>
internal sealed class PlaceholderView : FlippedView
{
    private readonly NSTextField _title = Theme.Label(string.Empty, Theme.Mono(20), Theme.Ink);
    private readonly NSTextField _body = Theme.WrappingLabel(string.Empty, Theme.Mono(12));

    internal PlaceholderView()
    {
        AddSubview(_title);
        AddSubview(_body);
    }

    internal void Load(string title, string body)
    {
        _title.StringValue = title;
        _body.StringValue = body;
        NeedsLayout = true;
    }

    protected override void LayoutChildren()
    {
        var width = Math.Min((double)Bounds.Width, 680);
        _title.Frame = new CGRect(0, 6, width, 30);
        var height = _body.Cell.CellSizeForBounds(new CGRect(0, 0, width, 1000)).Height;
        _body.Frame = new CGRect(0, 50, width, height);
    }
}
