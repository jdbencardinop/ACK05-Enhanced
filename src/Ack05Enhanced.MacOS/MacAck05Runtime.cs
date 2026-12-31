using System.Runtime.Versioning;
using Ack05Enhanced.Core;

namespace Ack05Enhanced.MacOS;

/// <summary>
/// Wires the OS-neutral live runtime to the macOS IOHID, CGEvent, window list,
/// and open(1) adapters.
/// </summary>
[SupportedOSPlatform("macos")]
public static class MacAck05Runtime
{
    public static Ack05LiveRuntime Create(
        bool allowTargetLaunch = true,
        CGEventInputInjector? injector = null) =>
        new(
            new MacHidAck05ReportSourceFactory(enableBitmask: true),
            injector ?? new CGEventInputInjector(),
            new MacForegroundProcessProvider(),
            allowTargetLaunch ? new OpenCommandTargetLauncher() : null);
}
