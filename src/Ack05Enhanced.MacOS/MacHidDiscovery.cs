using System.Runtime.Versioning;
using Ack05Enhanced.MacOS.Native;

namespace Ack05Enhanced.MacOS;

[SupportedOSPlatform("macos")]
public static class MacHidDiscovery
{
    /// <summary>Lists every present ACK05 HID interface. Never opens a device.</summary>
    public static IReadOnlyList<MacHidDeviceInfo> EnumerateAck05Devices() =>
        Enumerate(vendorCollectionOnly: false, allDevices: false);

    /// <summary>Lists every present HID interface; diagnostic only.</summary>
    public static IReadOnlyList<MacHidDeviceInfo> EnumerateAllDevices() =>
        Enumerate(vendorCollectionOnly: false, allDevices: true);

    internal static IReadOnlyList<MacHidDeviceInfo> Enumerate(
        bool vendorCollectionOnly,
        bool allDevices)
    {
        using var devices = CopyMatchingDevices(vendorCollectionOnly, allDevices);
        return devices.Devices.Select(ReadInfo).ToArray();
    }

    /// <summary>
    /// Copies matching IOHIDDevice references. Disposing releases the manager
    /// and the copied set; callers must CFRetain any device they keep.
    /// </summary>
    internal static MatchedDevices CopyMatchingDevices(bool vendorCollectionOnly, bool allDevices)
    {
        var manager = IOKit.IOHIDManagerCreate(IntPtr.Zero, 0);
        if (manager == IntPtr.Zero)
        {
            throw new InvalidOperationException("IOHIDManagerCreate failed.");
        }

        var matching = IntPtr.Zero;
        try
        {
            if (!allDevices)
            {
                matching = CoreFoundation.CreateMutableDictionary();
                CoreFoundation.SetNumber(matching, IOKit.VendorIdKey, MacHidDeviceInfo.Ack05VendorId);
                CoreFoundation.SetNumber(matching, IOKit.ProductIdKey, MacHidDeviceInfo.Ack05ProductId);
                if (vendorCollectionOnly)
                {
                    CoreFoundation.SetNumber(
                        matching,
                        IOKit.DeviceUsagePageKey,
                        MacHidDeviceInfo.Ack05VendorUsagePage);
                    CoreFoundation.SetNumber(
                        matching,
                        IOKit.DeviceUsageKey,
                        MacHidDeviceInfo.Ack05VendorUsage);
                }
            }

            IOKit.IOHIDManagerSetDeviceMatching(manager, matching);
            var set = IOKit.IOHIDManagerCopyDevices(manager);
            var devices = Array.Empty<IntPtr>();
            if (set != IntPtr.Zero)
            {
                devices = new IntPtr[CoreFoundation.CFSetGetCount(set)];
                CoreFoundation.CFSetGetValues(set, devices);
            }

            return new MatchedDevices(manager, set, devices);
        }
        catch
        {
            CoreFoundation.CFRelease(manager);
            throw;
        }
        finally
        {
            if (matching != IntPtr.Zero)
            {
                CoreFoundation.CFRelease(matching);
            }
        }
    }

    internal static MacHidDeviceInfo ReadInfo(IntPtr device)
    {
        int Int(string key) => (int)(IOKit.GetInt64Property(device, key) ?? 0);
        return new MacHidDeviceInfo(
            Int(IOKit.VendorIdKey),
            Int(IOKit.ProductIdKey),
            Int(IOKit.PrimaryUsagePageKey),
            Int(IOKit.PrimaryUsageKey),
            ReadUsagePairs(device),
            Int(IOKit.MaxInputReportSizeKey),
            Int(IOKit.MaxOutputReportSizeKey),
            IOKit.GetStringProperty(device, IOKit.ManufacturerKey),
            IOKit.GetStringProperty(device, IOKit.ProductKey),
            IOKit.GetStringProperty(device, IOKit.TransportKey),
            IOKit.GetInt64Property(device, IOKit.LocationIdKey));
    }

    private static IReadOnlyList<MacHidUsage> ReadUsagePairs(IntPtr device)
    {
        var usages = new List<MacHidUsage>();
        var pairs = IOKit.GetProperty(device, IOKit.DeviceUsagePairsKey);
        if (pairs != IntPtr.Zero &&
            CoreFoundation.CFGetTypeID(pairs) == CoreFoundation.CFArrayGetTypeID())
        {
            var count = CoreFoundation.CFArrayGetCount(pairs);
            for (nint index = 0; index < count; index++)
            {
                var pair = CoreFoundation.CFArrayGetValueAtIndex(pairs, index);
                if (CoreFoundation.CFGetTypeID(pair) != CoreFoundation.CFDictionaryGetTypeID())
                {
                    continue;
                }

                var page = CoreFoundation.ToInt64(
                    CoreFoundation.GetValue(pair, IOKit.DeviceUsagePageKey));
                var usage = CoreFoundation.ToInt64(
                    CoreFoundation.GetValue(pair, IOKit.DeviceUsageKey));
                if (page.HasValue && usage.HasValue)
                {
                    usages.Add(new MacHidUsage((int)page.Value, (int)usage.Value));
                }
            }
        }

        if (usages.Count == 0)
        {
            var page = IOKit.GetInt64Property(device, IOKit.PrimaryUsagePageKey);
            var usage = IOKit.GetInt64Property(device, IOKit.PrimaryUsageKey);
            if (page.HasValue && usage.HasValue)
            {
                usages.Add(new MacHidUsage((int)page.Value, (int)usage.Value));
            }
        }

        return usages;
    }

    internal sealed class MatchedDevices : IDisposable
    {
        private readonly IntPtr _manager;
        private readonly IntPtr _set;

        internal MatchedDevices(IntPtr manager, IntPtr set, IntPtr[] devices)
        {
            _manager = manager;
            _set = set;
            Devices = devices;
        }

        internal IReadOnlyList<IntPtr> Devices { get; }

        public void Dispose()
        {
            if (_set != IntPtr.Zero)
            {
                CoreFoundation.CFRelease(_set);
            }

            CoreFoundation.CFRelease(_manager);
        }
    }
}
