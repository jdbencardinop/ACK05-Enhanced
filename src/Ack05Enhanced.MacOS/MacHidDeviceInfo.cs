namespace Ack05Enhanced.MacOS;

public readonly record struct MacHidUsage(int UsagePage, int Usage);

public sealed record MacHidDeviceInfo(
    int VendorId,
    int ProductId,
    int PrimaryUsagePage,
    int PrimaryUsage,
    IReadOnlyList<MacHidUsage> Usages,
    int MaxInputReportSize,
    int MaxOutputReportSize,
    string? Manufacturer,
    string? Product,
    string? Transport,
    long? LocationId)
{
    public const int Ack05VendorId = 0x28BD;
    public const int Ack05ProductId = 0x0202;
    public const int Ack05VendorUsagePage = 0xFF0A;
    public const int Ack05VendorUsage = 0x0001;

    public bool IsAck05 => VendorId == Ack05VendorId && ProductId == Ack05ProductId;

    /// <summary>
    /// macOS exposes one IOHIDDevice per interface, so the vendor collection may
    /// share a device with other top-level collections.
    /// </summary>
    public bool IsAck05VendorCollection =>
        IsAck05 && Usages.Contains(new MacHidUsage(Ack05VendorUsagePage, Ack05VendorUsage));
}
