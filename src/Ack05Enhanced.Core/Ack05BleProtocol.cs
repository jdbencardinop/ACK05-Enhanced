namespace Ack05Enhanced.Core;

public enum Ack05BleNotification
{
    Ignore,
    Snapshot,
    SessionEnd,
}

/// <summary>Vendor GATT notifications, independent of HID report lengths and quirks.</summary>
public static class Ack05BleProtocol
{
    public const ushort Service = 0xFFE0;
    public const ushort Command = 0x0001;
    public const ushort Acknowledgement = 0x0002;
    public const ushort State = 0x0003;
    public const int StateFrameLength = 10;

    /// <summary>
    /// Only Snapshot carries input, including a valid all-up state. Adapters must
    /// end the current read stream on SessionEnd, not enqueue a release report.
    /// </summary>
    public static Ack05BleNotification Decode(
        ushort characteristic,
        ReadOnlySpan<byte> notification,
        out Ack05Snapshot snapshot)
    {
        snapshot = default;
        if (characteristic != State || notification.Length < 2 || notification[0] != 0x02)
        {
            return Ack05BleNotification.Ignore;
        }

        if (notification[1] == 0xF8)
        {
            return Ack05BleNotification.SessionEnd;
        }

        if (notification is not [_, 0xF0, _, <= 0x07, 0, 0, 0, <= 2, 0, 0])
        {
            return Ack05BleNotification.Ignore;
        }

        var roller = notification[7] switch
        {
            1 => RollerPulse.Clockwise,
            2 => RollerPulse.CounterClockwise,
            _ => RollerPulse.None,
        };
        var held = (ushort)(notification[2] | (notification[3] << 8));
        snapshot = new Ack05Snapshot(held, roller);
        return Ack05BleNotification.Snapshot;
    }
}
