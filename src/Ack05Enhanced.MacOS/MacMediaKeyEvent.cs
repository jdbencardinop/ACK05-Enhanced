namespace Ack05Enhanced.MacOS;

/// <summary>
/// Encodes the NSSystemDefined (subtype 8, auxiliary control button) event
/// that macOS uses for keyboard media keys.
/// </summary>
internal static class MacMediaKeyEvent
{
    internal const nuint SystemDefinedEventType = 14;
    internal const short AuxControlButtonSubtype = 8;
    private const int KeyDownState = 0x0A;
    private const int KeyUpState = 0x0B;

    internal static nint Data1(int mediaKeyType, bool down) =>
        (mediaKeyType << 16) | ((down ? KeyDownState : KeyUpState) << 8);

    internal static nuint ModifierFlags(bool down) =>
        (nuint)((down ? KeyDownState : KeyUpState) << 8);
}
