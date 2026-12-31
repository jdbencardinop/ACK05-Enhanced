using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS;
using AppKit;
using Foundation;

namespace Ack05Enhanced.Mac;

/// <summary>
/// Owns the Output ON runtime for the app. All members run on the main thread; runtime
/// events are marshaled there before they reach listeners.
/// </summary>
internal sealed class LiveController : IAsyncDisposable
{
    private const string InputMonitoringSettings =
        "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent";
    private const string AccessibilitySettings =
        "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility";

    private readonly Ack05LiveRuntime _runtime;
    private RadialOverlay? _overlay;
    private NSTimer? _previewTimer;
    private bool _menuOpen;
    private bool _confirmed;
    private bool _disposed;

    internal LiveController()
    {
        var injector = new CGEventInputInjector();
        injector.UnsupportedKey += key => OnMain(() => Message?.Invoke($"Skipped {MacNames.Key(key)}: macOS cannot send it."));
        _runtime = MacAck05Runtime.Create(allowTargetLaunch: true, injector);
        _runtime.StatusChanged += status => OnMain(() => OnStatusChanged(status));
        _runtime.Notification += message => OnMain(() => Message?.Invoke(message));
        _runtime.RadialMenuChanged += state => OnMain(() => OnRadialMenuChanged(state));
    }

    internal event Action<Ack05LiveState>? StateChanged;

    internal event Action<string>? Message;

    internal Ack05LiveState State { get; private set; } = Ack05LiveState.Stopped;

    internal bool IsActive => _runtime.IsActive;

    internal bool IsBusy { get; private set; }

    internal bool CanPreview => !_disposed && !IsActive && !IsBusy;

    internal void Preview(Ack05RadialMenuDefinition menu, int index)
    {
        if (!CanPreview) return;
        DismissPreview();
        (_overlay ??= new()).Present(MacRadialOverlay.Preview(menu, index), preview: true);
        _previewTimer = NSTimer.CreateScheduledTimer(4, timer =>
        {
            if (timer == _previewTimer) DismissPreview();
        });
    }

    internal void DismissPreview()
    {
        if (_previewTimer is null) return;
        _previewTimer.Invalidate();
        _previewTimer = null;
        _overlay?.OrderOut(null);
    }

    internal bool CancelOverlay()
    {
        if (_previewTimer is not null)
        {
            DismissPreview();
            return true;
        }
        if (_disposed || !_menuOpen) return false;
        _runtime.CancelRadialMenu();
        return true;
    }

    internal static string StateTitle(Ack05LiveState state) => state switch
    {
        Ack05LiveState.Stopped => "Output OFF",
        Ack05LiveState.WaitingForDevice => "Output ON",
        Ack05LiveState.Connected => "Output ON",
        _ => "Output ERR",
    };

    internal static string StateDescription(Ack05LiveState state) => state switch
    {
        Ack05LiveState.Stopped => "output off",
        Ack05LiveState.WaitingForDevice => "output on; waiting for device",
        Ack05LiveState.Connected => "output on and connected",
        _ => "output error",
    };

    internal static NSColor StateColor(Ack05LiveState state) => state switch
    {
        Ack05LiveState.Stopped => Theme.Disabled,
        Ack05LiveState.WaitingForDevice => Theme.LiveWarn,
        Ack05LiveState.Connected => Theme.LiveOn,
        _ => Theme.LiveError,
    };

    /// <summary>
    /// Turns output off, or validates, confirms, checks permissions, and turns it on.
    /// The document is re-read after each prompt because menu commands can replace or
    /// edit it while a sheet is open.
    /// </summary>
    internal async Task ToggleAsync(NSWindow? window, Func<Ack05EditorDocument> currentDocument)
    {
        if (IsBusy || _disposed)
        {
            return;
        }

        DismissPreview();
        IsBusy = true;
        StateChanged?.Invoke(State);
        try
        {
            if (_runtime.IsActive)
            {
                Message?.Invoke("Turning ACK05 output off...");
                await _runtime.StopAsync();
                return;
            }

            if (!await ValidateAsync(window, currentDocument()))
            {
                return;
            }

            if (!_confirmed && !await ConfirmAsync(window, currentDocument().Configuration))
            {
                return;
            }

            _confirmed = true;
            if (!await EnsurePermissionsAsync(window))
            {
                return;
            }

            var document = currentDocument();
            if (!await ValidateAsync(window, document))
            {
                return;
            }

            var configuration = document.Configuration;
            Message?.Invoke("Enabling ACK05 output...");
            await _runtime.StartAsync(configuration);

            var latest = currentDocument();
            if (!ReferenceEquals(latest.Configuration, configuration) && ApplyIfRunning(latest) is { } applied)
            {
                Message?.Invoke(applied);
            }
        }
        catch (Exception exception)
        {
            OnStatusChanged(new Ack05LiveStatus(Ack05LiveState.Error, exception.Message));
            await Alerts.ShowAsync(window, NSAlertStyle.Critical, "ACK05 output failed", exception.Message, "OK");
        }
        finally
        {
            IsBusy = false;
            StateChanged?.Invoke(State);
        }
    }

    /// <summary>Pushes a valid configuration into running output. Returns a status message or null.</summary>
    internal string? ApplyIfRunning(Ack05EditorDocument document)
    {
        if (!_runtime.IsRunning || document.Validate().Count > 0)
        {
            return null;
        }

        try
        {
            return _runtime.UpdateConfiguration(document.Configuration)
                ? "Applied configuration to active output."
                : null;
        }
        catch (Exception exception)
        {
            return $"Active output kept its previous configuration: {exception.Message}";
        }
    }

    internal Task StopAsync() => _runtime.IsActive ? _runtime.StopAsync() : Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DismissPreview();
        _overlay?.OrderOut(null);
        _overlay?.Dispose();
        _overlay = null;
        await _runtime.DisposeAsync();
    }

    private async Task<bool> ValidateAsync(NSWindow? window, Ack05EditorDocument document)
    {
        var errors = document.Validate();
        if (errors.Count == 0)
        {
            return true;
        }

        Message?.Invoke(errors[0]);
        await Alerts.ShowAsync(window, NSAlertStyle.Critical, "Invalid configuration", string.Join("\n", errors.Take(8)), "OK");
        return false;
    }

    private static async Task<bool> ConfirmAsync(NSWindow? window, Ack05Configuration configuration)
    {
        var text =
            "This opens the ACK05 HID interface, sends the documented raw-mode command, and posts macOS " +
            "keyboard, mouse, and media events. Open Target bindings may also launch apps, files, folders, " +
            "or URLs. It does not change drivers, firmware, or pairing.";
        var unsupported = MacKeyCodeMap.FindUnsupportedKeys(configuration);
        if (unsupported.Count > 0)
        {
            text += $"\n\nmacOS cannot send these keys, so they are skipped: {string.Join(", ", unsupported.Select(MacNames.Key))}.";
        }

        var response = await Alerts.ShowAsync(window, NSAlertStyle.Warning, "Enable ACK05 output?", text, "Enable Output", "Cancel");
        return response == 0;
    }

    private static async Task<bool> EnsurePermissionsAsync(NSWindow? window)
    {
        if (MacPermissions.InputMonitoring != MacPermissionState.Granted)
        {
            MacPermissions.RequestInputMonitoring();
        }

        if (MacPermissions.Accessibility != MacPermissionState.Granted)
        {
            MacPermissions.RequestAccessibility();
        }

        var missing = new List<(string Name, string Purpose, string Url)>();
        if (MacPermissions.InputMonitoring != MacPermissionState.Granted)
        {
            missing.Add(("Input Monitoring", "read the ACK05 buttons and dial", InputMonitoringSettings));
        }

        if (MacPermissions.Accessibility != MacPermissionState.Granted)
        {
            missing.Add(("Accessibility", "send keyboard, mouse, and media events", AccessibilitySettings));
        }

        if (missing.Count == 0)
        {
            return true;
        }

        var lines = string.Join("\n", missing.Select(item => $"• {item.Name}: to {item.Purpose}."));
        var response = await Alerts.ShowAsync(
            window,
            NSAlertStyle.Informational,
            "ACK05 Enhanced needs macOS permission",
            $"{lines}\n\nAllow ACK05 Enhanced in System Settings › Privacy & Security, then turn output on again. " +
            "macOS may ask you to quit and reopen the app first.",
            $"Open {missing[0].Name} Settings",
            "Cancel");
        if (response == 0)
        {
            NSWorkspace.SharedWorkspace.OpenUrl(new NSUrl(missing[0].Url));
        }

        return false;
    }

    private void OnStatusChanged(Ack05LiveStatus status)
    {
        if (_disposed)
        {
            return;
        }

        State = status.State;
        if (State != Ack05LiveState.Connected && _previewTimer is null)
        {
            _menuOpen = false;
            _overlay?.OrderOut(null);
        }
        StateChanged?.Invoke(State);
        Message?.Invoke(status.State switch
        {
            Ack05LiveState.Stopped => "Output off; pressed keys released.",
            Ack05LiveState.WaitingForDevice => string.IsNullOrWhiteSpace(status.Message)
                ? "Output on; waiting for ACK05..."
                : $"Output on; waiting for ACK05 ({status.Message})",
            Ack05LiveState.Connected => "Output on; ACK05 connected.",
            _ => $"Output error: {status.Message}",
        });
    }

    private void OnRadialMenuChanged(Ack05RadialMenuState state)
    {
        if (_disposed || _previewTimer is not null) return;
        _menuOpen = state.IsOpen && State == Ack05LiveState.Connected && _runtime.IsRunning;
        if (!_menuOpen)
        {
            _overlay?.OrderOut(null);
            return;
        }

        (_overlay ??= new()).Present(state, preview: false);
        var selected = state.SelectedIndex >= 0 && state.SelectedIndex < state.Labels.Length
            ? state.Labels[state.SelectedIndex]
            : "none";
        Message?.Invoke($"Radial menu {state.Name}: {selected}");
    }

    private static void OnMain(Action action) => NSApplication.SharedApplication.BeginInvokeOnMainThread(action);
}

/// <summary>Shows alerts as sheets when a window is visible, otherwise app-modal.</summary>
internal static class Alerts
{
    /// <summary>Returns the zero-based index of the clicked button.</summary>
    internal static Task<int> ShowAsync(NSWindow? window, NSAlertStyle style, string message, string informative, params string[] buttons)
    {
        var alert = new NSAlert
        {
            AlertStyle = style,
            MessageText = message,
            InformativeText = informative,
        };
        foreach (var button in buttons)
        {
            alert.AddButton(button);
        }

        if (buttons.Length > 1 && buttons[^1] == "Cancel")
        {
            alert.Buttons[^1].KeyEquivalent = "\u001b";
        }

        var completion = new TaskCompletionSource<int>();
        if (window is { IsVisible: true } && window.AttachedSheet is null)
        {
            alert.BeginSheetForResponse(window, response => completion.TrySetResult(Index(response)));
        }
        else
        {
            Theme.ActivateApp();
            completion.TrySetResult(Index(alert.RunModal()));
        }

        return completion.Task;
    }

    private static int Index(nint response) => (int)(response - (nint)(long)NSAlertButtonReturn.First);
}
