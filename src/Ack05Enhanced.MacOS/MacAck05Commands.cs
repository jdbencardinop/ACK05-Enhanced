namespace Ack05Enhanced.MacOS;

internal static class MacAck05Commands
{
    internal const byte ReportId = 0x02;
    private const int DefaultOutputReportLength = 32;

    /// <summary>
    /// Builds the vendor raw (bitmask) mode command. macOS IOHIDDeviceSetReport
    /// takes the report ID separately but, like hidapi, the buffer still starts
    /// with the report ID byte when the device uses numbered reports.
    /// </summary>
    internal static byte[] CreateBitmaskModeReport(int maxOutputReportSize)
    {
        var length = maxOutputReportSize is >= 10 and <= 64
            ? maxOutputReportSize
            : DefaultOutputReportLength;
        var command = new byte[length];
        command[0] = ReportId;
        command[1] = 0xB0;
        command[2] = 0x04;
        return command;
    }
}
