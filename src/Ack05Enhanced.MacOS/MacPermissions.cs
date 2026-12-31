using System.Runtime.Versioning;
using Ack05Enhanced.MacOS.Native;

namespace Ack05Enhanced.MacOS;

public enum MacPermissionState
{
    Granted,
    Denied,
    Unknown,
}

/// <summary>
/// macOS privacy permissions. TCC attributes them to the responsible app: the
/// terminal when running the CLI, or the app bundle for the menu bar app.
/// </summary>
[SupportedOSPlatform("macos")]
public static class MacPermissions
{
    /// <summary>Input Monitoring, needed to open the ACK05 HID interface.</summary>
    public static MacPermissionState InputMonitoring =>
        IOKit.IOHIDCheckAccess(IOKit.RequestTypeListenEvent) switch
        {
            0 => MacPermissionState.Granted,
            1 => MacPermissionState.Denied,
            _ => MacPermissionState.Unknown,
        };

    /// <summary>Accessibility (post events), needed for synthetic output.</summary>
    public static MacPermissionState Accessibility =>
        CoreGraphics.CGPreflightPostEventAccess()
            ? MacPermissionState.Granted
            : MacPermissionState.Denied;

    /// <summary>Shows the system prompt if the user has not decided yet.</summary>
    public static bool RequestInputMonitoring() =>
        IOKit.IOHIDRequestAccess(IOKit.RequestTypeListenEvent);

    /// <summary>Shows the system prompt if the user has not decided yet.</summary>
    public static bool RequestAccessibility() =>
        CoreGraphics.CGRequestPostEventAccess();
}
