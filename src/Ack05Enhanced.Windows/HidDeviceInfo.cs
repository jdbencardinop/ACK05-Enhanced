namespace Ack05Enhanced.Windows;

public sealed record HidDeviceInfo(
    string Path,
    ushort VendorId,
    ushort ProductId,
    ushort UsagePage,
    ushort Usage,
    ushort InputReportLength,
    ushort OutputReportLength,
    string? Manufacturer,
    string? Product)
{
    internal const ushort Ack05VendorId = 0x28BD;
    internal const ushort Ack05ProductId = 0x0202;

    public bool IsAck05 => VendorId == Ack05VendorId && ProductId == Ack05ProductId;

    public bool IsAck05VendorCollection =>
        IsAck05 && UsagePage == 0xFF0A && Usage == 0x0001;
}
