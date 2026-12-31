using System.Runtime.InteropServices;

namespace Ack05Enhanced.MacOS.Native;

internal static class ObjectiveC
{
    internal const string Library = "/usr/lib/libobjc.A.dylib";
    internal const string AppKitLibrary = "/System/Library/Frameworks/AppKit.framework/AppKit";

    [StructLayout(LayoutKind.Sequential)]
    internal struct CGPoint
    {
        public double X;
        public double Y;
    }

    [DllImport(Library)]
    internal static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Library)]
    internal static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Library)]
    internal static extern IntPtr objc_autoreleasePoolPush();

    [DllImport(Library)]
    internal static extern void objc_autoreleasePoolPop(IntPtr pool);

    [DllImport(Library, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector);

    // +[NSEvent otherEventWithType:location:modifierFlags:timestamp:windowNumber:
    //   context:subtype:data1:data2:]
    [DllImport(Library, EntryPoint = "objc_msgSend")]
    internal static extern IntPtr SendOtherEvent(
        IntPtr receiver,
        IntPtr selector,
        nuint type,
        CGPoint location,
        nuint modifierFlags,
        double timestamp,
        nint windowNumber,
        IntPtr context,
        short subtype,
        nint data1,
        nint data2);
}
