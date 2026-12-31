using System.Runtime.Versioning;
using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS.Native;

namespace Ack05Enhanced.MacOS;

/// <summary>
/// Reports the executable name of the app that owns the frontmost normal
/// window. Reading window owners does not require Screen Recording access.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacForegroundProcessProvider : IForegroundProcessProvider
{
    private const string WindowLayerKey = "kCGWindowLayer";
    private const string WindowOwnerPidKey = "kCGWindowOwnerPID";

    public string? GetForegroundProcessName()
    {
        var pid = GetForegroundProcessId();
        if (pid is null)
        {
            return null;
        }

        var path = LibProc.GetExecutablePath(pid.Value);
        return string.IsNullOrEmpty(path) ? null : Path.GetFileName(path);
    }

    internal static int? GetForegroundProcessId()
    {
        var windows = CoreGraphics.CGWindowListCopyWindowInfo(
            CoreGraphics.WindowListOptionOnScreenOnly | CoreGraphics.WindowListExcludeDesktopElements,
            CoreGraphics.NullWindowId);
        if (windows == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            // Windows are ordered front to back; layer 0 holds normal app windows.
            var count = CoreFoundation.CFArrayGetCount(windows);
            for (nint index = 0; index < count; index++)
            {
                var window = CoreFoundation.CFArrayGetValueAtIndex(windows, index);
                if (CoreFoundation.ToInt64(CoreFoundation.GetValue(window, WindowLayerKey)) != 0)
                {
                    continue;
                }

                var pid = CoreFoundation.ToInt64(CoreFoundation.GetValue(window, WindowOwnerPidKey));
                if (pid is > 0)
                {
                    return (int)pid.Value;
                }
            }

            return null;
        }
        finally
        {
            CoreFoundation.CFRelease(windows);
        }
    }
}
