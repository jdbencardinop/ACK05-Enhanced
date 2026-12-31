using System.Runtime.InteropServices;

namespace Ack05Enhanced.MacOS.Native;

internal static unsafe class IOKit
{
    internal const string Library = "/System/Library/Frameworks/IOKit.framework/IOKit";

    internal const int ReturnSuccess = 0;
    internal const int ReturnNoDevice = unchecked((int)0xE00002C0);
    internal const int ReturnExclusiveAccess = unchecked((int)0xE00002C5);
    internal const int ReturnNotOpen = unchecked((int)0xE00002CD);
    internal const int ReturnNotPermitted = unchecked((int)0xE00002E2);
    internal const int ReturnNotPrivileged = unchecked((int)0xE00002C1);

    internal const int ReportTypeOutput = 1;
    internal const int RequestTypePostEvent = 0;
    internal const int RequestTypeListenEvent = 1;

    internal const string VendorIdKey = "VendorID";
    internal const string ProductIdKey = "ProductID";
    internal const string DeviceUsagePageKey = "DeviceUsagePage";
    internal const string DeviceUsageKey = "DeviceUsage";
    internal const string DeviceUsagePairsKey = "DeviceUsagePairs";
    internal const string PrimaryUsagePageKey = "PrimaryUsagePage";
    internal const string PrimaryUsageKey = "PrimaryUsage";
    internal const string MaxInputReportSizeKey = "MaxInputReportSize";
    internal const string MaxOutputReportSizeKey = "MaxOutputReportSize";
    internal const string ManufacturerKey = "Manufacturer";
    internal const string ProductKey = "Product";
    internal const string TransportKey = "Transport";
    internal const string LocationIdKey = "LocationID";

    [DllImport(Library)]
    internal static extern IntPtr IOHIDManagerCreate(IntPtr allocator, uint options);

    [DllImport(Library)]
    internal static extern void IOHIDManagerSetDeviceMatching(IntPtr manager, IntPtr matching);

    [DllImport(Library)]
    internal static extern IntPtr IOHIDManagerCopyDevices(IntPtr manager);

    [DllImport(Library)]
    internal static extern IntPtr IOHIDDeviceGetProperty(IntPtr device, IntPtr key);

    [DllImport(Library)]
    internal static extern int IOHIDDeviceOpen(IntPtr device, uint options);

    [DllImport(Library)]
    internal static extern int IOHIDDeviceClose(IntPtr device, uint options);

    [DllImport(Library)]
    internal static extern void IOHIDDeviceScheduleWithRunLoop(
        IntPtr device,
        IntPtr runLoop,
        IntPtr mode);

    [DllImport(Library)]
    internal static extern void IOHIDDeviceUnscheduleFromRunLoop(
        IntPtr device,
        IntPtr runLoop,
        IntPtr mode);

    [DllImport(Library)]
    internal static extern void IOHIDDeviceRegisterInputReportCallback(
        IntPtr device,
        byte* report,
        nint reportLength,
        delegate* unmanaged<IntPtr, int, IntPtr, int, uint, byte*, nint, void> callback,
        IntPtr context);

    [DllImport(Library)]
    internal static extern void IOHIDDeviceRegisterRemovalCallback(
        IntPtr device,
        delegate* unmanaged<IntPtr, int, IntPtr, void> callback,
        IntPtr context);

    [DllImport(Library)]
    internal static extern int IOHIDDeviceSetReport(
        IntPtr device,
        int reportType,
        nint reportId,
        byte* report,
        nint reportLength);

    [DllImport(Library)]
    internal static extern int IOHIDCheckAccess(int requestType);

    [DllImport(Library)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool IOHIDRequestAccess(int requestType);

    internal static IntPtr GetProperty(IntPtr device, string key)
    {
        var cfKey = CoreFoundation.CreateString(key);
        try
        {
            return IOHIDDeviceGetProperty(device, cfKey);
        }
        finally
        {
            CoreFoundation.CFRelease(cfKey);
        }
    }

    internal static long? GetInt64Property(IntPtr device, string key) =>
        CoreFoundation.ToInt64(GetProperty(device, key));

    internal static string? GetStringProperty(IntPtr device, string key) =>
        CoreFoundation.ToManagedString(GetProperty(device, key));

    internal static string DescribeReturn(int result) => result switch
    {
        ReturnSuccess => "success",
        ReturnNoDevice => "no such device (0xE00002C0)",
        ReturnNotPrivileged => "not privileged (0xE00002C1)",
        ReturnExclusiveAccess => "another process has exclusive access (0xE00002C5)",
        ReturnNotOpen => "device not open (0xE00002CD)",
        ReturnNotPermitted =>
            "not permitted (0xE00002E2); grant Input Monitoring in System Settings > " +
            "Privacy & Security to the app or terminal running ACK05 Enhanced",
        _ => $"IOReturn 0x{unchecked((uint)result):X8}",
    };
}
