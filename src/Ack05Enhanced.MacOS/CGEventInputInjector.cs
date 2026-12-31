using System.Runtime.Versioning;
using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS.Native;
using static Ack05Enhanced.MacOS.Native.CoreGraphics;

namespace Ack05Enhanced.MacOS;

/// <summary>
/// Posts synthetic keyboard, media-key, and scroll events at the HID event tap.
/// Requires the Accessibility (post event) permission for the responsible app.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class CGEventInputInjector : IAck05InputInjector
{
    private readonly object _sync = new();
    private readonly MacModifierState _modifiers = new();
    private readonly Lazy<MediaKeyPoster> _media = new(() => new MediaKeyPoster());

    /// <summary>Raised when a key has no macOS equivalent and is skipped.</summary>
    public event Action<Ack05KeyboardKey>? UnsupportedKey;

    public void KeyDown(Ack05KeyboardKey key) => SendKey(key, down: true);

    public void KeyUp(Ack05KeyboardKey key) => SendKey(key, down: false);

    public void MouseWheel(int steps)
    {
        if (steps == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(steps), "Wheel steps cannot be zero.");
        }

        lock (_sync)
        {
            var eventRef = CGEventCreateScrollWheelEvent2(
                IntPtr.Zero,
                ScrollEventUnitLine,
                1,
                steps,
                0,
                0);
            Post(eventRef, _modifiers.Compose(HardwareFlags()), type: null);
        }
    }

    private void SendKey(Ack05KeyboardKey key, bool down)
    {
        var mapping = MacKeyCodeMap.Get(key);
        lock (_sync)
        {
            switch (mapping.Kind)
            {
                case MacKeyKind.Key:
                    Post(
                        CGEventCreateKeyboardEvent(IntPtr.Zero, mapping.KeyCode, down),
                        _modifiers.Compose(HardwareFlags(), mapping.Flags),
                        type: null);
                    break;
                case MacKeyKind.Modifier:
                    _modifiers.Apply(key, down);
                    Post(
                        CGEventCreateKeyboardEvent(IntPtr.Zero, mapping.KeyCode, down),
                        _modifiers.Compose(HardwareFlags()),
                        EventTypeFlagsChanged);
                    break;
                case MacKeyKind.Media:
                    _media.Value.Post(mapping.MediaKeyType, down);
                    break;
                default:
                    if (down)
                    {
                        UnsupportedKey?.Invoke(key);
                    }

                    break;
            }
        }
    }

    private static ulong HardwareFlags() =>
        CGEventSourceFlagsState(EventSourceStateHidSystemState);

    private static void Post(IntPtr eventRef, ulong flags, uint? type)
    {
        if (eventRef == IntPtr.Zero)
        {
            throw new InvalidOperationException("macOS could not create the synthetic CGEvent.");
        }

        try
        {
            if (type.HasValue)
            {
                CGEventSetType(eventRef, type.Value);
            }

            CGEventSetFlags(eventRef, flags);
            CGEventPost(HidEventTap, eventRef);
        }
        finally
        {
            CoreFoundation.CFRelease(eventRef);
        }
    }

    private sealed class MediaKeyPoster
    {
        private readonly IntPtr _eventClass;
        private readonly IntPtr _otherEventSelector;
        private readonly IntPtr _cgEventSelector;

        internal MediaKeyPoster()
        {
            System.Runtime.InteropServices.NativeLibrary.Load(ObjectiveC.AppKitLibrary);
            _eventClass = ObjectiveC.objc_getClass("NSEvent");
            _otherEventSelector = ObjectiveC.sel_registerName(
                "otherEventWithType:location:modifierFlags:timestamp:windowNumber:context:subtype:data1:data2:");
            _cgEventSelector = ObjectiveC.sel_registerName("CGEvent");
            if (_eventClass == IntPtr.Zero)
            {
                throw new InvalidOperationException("AppKit NSEvent is unavailable.");
            }
        }

        internal void Post(int mediaKeyType, bool down)
        {
            var pool = ObjectiveC.objc_autoreleasePoolPush();
            try
            {
                var nsEvent = ObjectiveC.SendOtherEvent(
                    _eventClass,
                    _otherEventSelector,
                    MacMediaKeyEvent.SystemDefinedEventType,
                    default,
                    MacMediaKeyEvent.ModifierFlags(down),
                    0,
                    0,
                    IntPtr.Zero,
                    MacMediaKeyEvent.AuxControlButtonSubtype,
                    MacMediaKeyEvent.Data1(mediaKeyType, down),
                    -1);
                var eventRef = nsEvent == IntPtr.Zero
                    ? IntPtr.Zero
                    : ObjectiveC.SendIntPtr(nsEvent, _cgEventSelector);
                if (eventRef == IntPtr.Zero)
                {
                    throw new InvalidOperationException("macOS could not create the media key event.");
                }

                // The CGEvent is owned by the autoreleased NSEvent.
                CGEventPost(HidEventTap, eventRef);
            }
            finally
            {
                ObjectiveC.objc_autoreleasePoolPop(pool);
            }
        }
    }
}
