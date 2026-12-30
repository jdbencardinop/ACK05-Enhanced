using System.Runtime.InteropServices;
using System.Text;

namespace Ack05Enhanced.MacOS.Native;

internal static class CoreFoundation
{
    internal const string Library =
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    internal const uint StringEncodingUtf8 = 0x08000100;
    internal const nint NumberSInt64Type = 4;
    internal const int RunLoopRunFinished = 1;

    private static readonly Lazy<IntPtr> LibraryHandle =
        new(() => NativeLibrary.Load(Library));

    internal static IntPtr TypeDictionaryKeyCallBacks =>
        NativeLibrary.GetExport(LibraryHandle.Value, "kCFTypeDictionaryKeyCallBacks");

    internal static IntPtr TypeDictionaryValueCallBacks =>
        NativeLibrary.GetExport(LibraryHandle.Value, "kCFTypeDictionaryValueCallBacks");

    internal static IntPtr RunLoopDefaultMode => Marshal.ReadIntPtr(
        NativeLibrary.GetExport(LibraryHandle.Value, "kCFRunLoopDefaultMode"));

    [DllImport(Library)]
    internal static extern void CFRelease(IntPtr value);

    [DllImport(Library)]
    internal static extern IntPtr CFRetain(IntPtr value);

    [DllImport(Library)]
    internal static extern nuint CFGetTypeID(IntPtr value);

    [DllImport(Library)]
    internal static extern nuint CFStringGetTypeID();

    [DllImport(Library)]
    internal static extern nuint CFNumberGetTypeID();

    [DllImport(Library)]
    internal static extern nuint CFArrayGetTypeID();

    [DllImport(Library)]
    internal static extern nuint CFDictionaryGetTypeID();

    [DllImport(Library)]
    private static extern IntPtr CFStringCreateWithCString(
        IntPtr allocator,
        byte[] value,
        uint encoding);

    [DllImport(Library)]
    private static extern nint CFStringGetLength(IntPtr value);

    [DllImport(Library)]
    private static extern nint CFStringGetMaximumSizeForEncoding(nint length, uint encoding);

    [DllImport(Library)]
    private static extern byte CFStringGetCString(
        IntPtr value,
        byte[] buffer,
        nint bufferSize,
        uint encoding);

    [DllImport(Library)]
    private static extern IntPtr CFNumberCreate(IntPtr allocator, nint type, ref long value);

    [DllImport(Library)]
    private static extern byte CFNumberGetValue(IntPtr number, nint type, out long value);

    [DllImport(Library)]
    internal static extern IntPtr CFDictionaryCreateMutable(
        IntPtr allocator,
        nint capacity,
        IntPtr keyCallBacks,
        IntPtr valueCallBacks);

    [DllImport(Library)]
    internal static extern void CFDictionarySetValue(IntPtr dictionary, IntPtr key, IntPtr value);

    [DllImport(Library)]
    internal static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);

    [DllImport(Library)]
    internal static extern nint CFSetGetCount(IntPtr set);

    [DllImport(Library)]
    internal static extern void CFSetGetValues(IntPtr set, [Out] IntPtr[] values);

    [DllImport(Library)]
    internal static extern nint CFArrayGetCount(IntPtr array);

    [DllImport(Library)]
    internal static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);

    [DllImport(Library)]
    internal static extern IntPtr CFRunLoopGetCurrent();

    [DllImport(Library)]
    internal static extern int CFRunLoopRunInMode(
        IntPtr mode,
        double seconds,
        byte returnAfterSourceHandled);

    /// <summary>Creates a +1 CFString that the caller must release.</summary>
    internal static IntPtr CreateString(string value) =>
        CFStringCreateWithCString(
            IntPtr.Zero,
            Encoding.UTF8.GetBytes(value + '\0'),
            StringEncodingUtf8);

    /// <summary>Creates a +1 CFNumber that the caller must release.</summary>
    internal static IntPtr CreateNumber(long value) =>
        CFNumberCreate(IntPtr.Zero, NumberSInt64Type, ref value);

    internal static string? ToManagedString(IntPtr value)
    {
        if (value == IntPtr.Zero || CFGetTypeID(value) != CFStringGetTypeID())
        {
            return null;
        }

        var length = CFStringGetLength(value);
        var size = CFStringGetMaximumSizeForEncoding(length, StringEncodingUtf8) + 1;
        var buffer = new byte[size];
        if (CFStringGetCString(value, buffer, size, StringEncodingUtf8) == 0)
        {
            return null;
        }

        var terminator = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, terminator < 0 ? buffer.Length : terminator);
    }

    internal static long? ToInt64(IntPtr value)
    {
        if (value == IntPtr.Zero || CFGetTypeID(value) != CFNumberGetTypeID())
        {
            return null;
        }

        return CFNumberGetValue(value, NumberSInt64Type, out var result) != 0
            ? result
            : null;
    }

    /// <summary>Creates a +1 mutable dictionary with CFType callbacks.</summary>
    internal static IntPtr CreateMutableDictionary() =>
        CFDictionaryCreateMutable(
            IntPtr.Zero,
            0,
            TypeDictionaryKeyCallBacks,
            TypeDictionaryValueCallBacks);

    internal static void SetNumber(IntPtr dictionary, string key, long value)
    {
        var cfKey = CreateString(key);
        var cfValue = CreateNumber(value);
        try
        {
            CFDictionarySetValue(dictionary, cfKey, cfValue);
        }
        finally
        {
            CFRelease(cfValue);
            CFRelease(cfKey);
        }
    }

    internal static IntPtr GetValue(IntPtr dictionary, string key)
    {
        var cfKey = CreateString(key);
        try
        {
            return CFDictionaryGetValue(dictionary, cfKey);
        }
        finally
        {
            CFRelease(cfKey);
        }
    }
}
