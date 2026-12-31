using System.Runtime.InteropServices;

namespace Ack05Enhanced.MacOS.Native;

internal static class CoreGraphics
{
    internal const string Library =
        "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    internal const uint HidEventTap = 0;
    internal const int EventSourceStateHidSystemState = 1;
    internal const uint EventTypeFlagsChanged = 12;
    internal const uint ScrollEventUnitLine = 1;
    internal const uint WindowListOptionOnScreenOnly = 1 << 0;
    internal const uint WindowListExcludeDesktopElements = 1 << 4;
    internal const uint NullWindowId = 0;

    [DllImport(Library)]
    internal static extern IntPtr CGEventCreateKeyboardEvent(
        IntPtr source,
        ushort virtualKey,
        [MarshalAs(UnmanagedType.U1)] bool keyDown);

    // CGEventCreateScrollWheelEvent is variadic, which P/Invoke cannot call
    // correctly on Apple silicon; the fixed-arity variant is macOS 10.13+.
    [DllImport(Library)]
    internal static extern IntPtr CGEventCreateScrollWheelEvent2(
        IntPtr source,
        uint units,
        uint wheelCount,
        int wheel1,
        int wheel2,
        int wheel3);

    [DllImport(Library)]
    internal static extern void CGEventSetFlags(IntPtr eventRef, ulong flags);

    [DllImport(Library)]
    internal static extern void CGEventSetType(IntPtr eventRef, uint type);

    [DllImport(Library)]
    internal static extern void CGEventPost(uint tap, IntPtr eventRef);

    [DllImport(Library)]
    internal static extern ulong CGEventSourceFlagsState(int stateId);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool CGPreflightPostEventAccess();

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool CGRequestPostEventAccess();

    [DllImport(Library)]
    internal static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint relativeToWindow);
}
