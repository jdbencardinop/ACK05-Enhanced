using Ack05Enhanced.Core;

namespace Ack05Enhanced.Windows;

/// <summary>
/// Wires the OS-neutral live runtime to the Windows HID, SendInput, foreground
/// window, and shell launcher adapters.
/// </summary>
public static class WindowsAck05Runtime
{
    public static Ack05LiveRuntime Create() =>
        new(
            new HidAck05ReportSourceFactory(enableBitmask: true),
            new User32WindowsInputInjector(),
            new WindowsForegroundProcessProvider(),
            new ShellAck05TargetLauncher());
}
