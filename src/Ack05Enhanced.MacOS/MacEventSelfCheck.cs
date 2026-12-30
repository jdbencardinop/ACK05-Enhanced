using System.Runtime.Versioning;
using Ack05Enhanced.MacOS.Native;
using static Ack05Enhanced.MacOS.Native.CoreGraphics;

namespace Ack05Enhanced.MacOS;

public readonly record struct MacSelfCheckResult(string Name, bool Passed, string Detail);

/// <summary>
/// Creates every kind of synthetic event the injector uses and releases it
/// without posting, proving the native bindings work without touching the
/// user's session.
/// </summary>
[SupportedOSPlatform("macos")]
public static class MacEventSelfCheck
{
    public static IReadOnlyList<MacSelfCheckResult> Run()
    {
        var results = new List<MacSelfCheckResult>
        {
            Check("keyboard event", () => Release(CGEventCreateKeyboardEvent(IntPtr.Zero, 0x31, true))),
            Check("modifier event", () =>
            {
                var eventRef = CGEventCreateKeyboardEvent(IntPtr.Zero, 0x37, true);
                if (eventRef != IntPtr.Zero)
                {
                    CGEventSetType(eventRef, EventTypeFlagsChanged);
                    CGEventSetFlags(eventRef, MacKeyCodeMap.FlagCommand | MacKeyCodeMap.DeviceLeftCommand);
                }

                return Release(eventRef);
            }),
            Check("scroll event", () => Release(CGEventCreateScrollWheelEvent2(
                IntPtr.Zero, ScrollEventUnitLine, 1, 1, 0, 0))),
            Check("media key event", CreateMediaEvent),
            Check("hardware modifier flags", () =>
                $"0x{CGEventSourceFlagsState(EventSourceStateHidSystemState) & MacKeyCodeMap.ModifierMask:X}"),
            Check("foreground process", () =>
                new MacForegroundProcessProvider().GetForegroundProcessName() ?? "none"),
            Check("HID enumeration", () =>
                $"{MacHidDiscovery.EnumerateAllDevices().Count} HID interface(s)"),
        };
        return results;
    }

    private static MacSelfCheckResult Check(string name, Func<string> action)
    {
        try
        {
            return new MacSelfCheckResult(name, true, action());
        }
        catch (Exception exception)
        {
            return new MacSelfCheckResult(name, false, exception.Message);
        }
    }

    private static string Release(IntPtr eventRef)
    {
        if (eventRef == IntPtr.Zero)
        {
            throw new InvalidOperationException("event creation returned null");
        }

        CoreFoundation.CFRelease(eventRef);
        return "created, not posted";
    }

    private static string CreateMediaEvent()
    {
        System.Runtime.InteropServices.NativeLibrary.Load(ObjectiveC.AppKitLibrary);
        var pool = ObjectiveC.objc_autoreleasePoolPush();
        try
        {
            var nsEvent = ObjectiveC.SendOtherEvent(
                ObjectiveC.objc_getClass("NSEvent"),
                ObjectiveC.sel_registerName(
                    "otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:"),
                MacMediaKeyEvent.SystemDefinedEventType,
                default,
                MacMediaKeyEvent.ModifierFlags(true),
                0,
                0,
                IntPtr.Zero,
                MacMediaKeyEvent.AuxControlButtonSubtype,
                MacMediaKeyEvent.Data1(MacKeyCodeMap.MediaPlay, true),
                -1);
            if (nsEvent == IntPtr.Zero)
            {
                throw new InvalidOperationException("NSEvent creation returned nil");
            }

            var eventRef = ObjectiveC.SendIntPtr(nsEvent, ObjectiveC.sel_registerName("CGEvent"));
            if (eventRef == IntPtr.Zero)
            {
                throw new InvalidOperationException("NSEvent.CGEvent returned null");
            }

            return "created, not posted";
        }
        finally
        {
            ObjectiveC.objc_autoreleasePoolPop(pool);
        }
    }
}
