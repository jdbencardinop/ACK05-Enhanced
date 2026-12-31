using System.Buffers.Binary;

namespace Ack05Enhanced.Windows;

internal sealed record WindowsBleEndpoint(string Id, string Name, bool IsPaired, bool IsConnected)
{
    internal const string PairedProperty = "System.Devices.Aep.IsPaired";
    internal const string ConnectedProperty = "System.Devices.Aep.IsConnected";

    internal static WindowsBleEndpoint FromProperties(
        string id, string name, IReadOnlyDictionary<string, object> properties) =>
        new(id, name,
            properties.TryGetValue(PairedProperty, out var paired) && paired is true,
            properties.TryGetValue(ConnectedProperty, out var connected) && connected is true);
}

internal sealed class WindowsBleDiscovery
{
    private string? _shortcutRemoteId;

    private WindowsBleDiscovery(bool shortcutRemote) => ShortcutRemote = shortcutRemote;

    internal bool ShortcutRemote { get; }

    internal static WindowsBleDiscovery? FromOptions(string[] options) => options switch
    {
        ["--subscribe"] => new(false),
        ["--subscribe", "--shortcut-remote"] => new(true),
        _ => null,
    };

    internal async ValueTask<WindowsBleReportSource?> TryOpenAsync(
        IEnumerable<WindowsBleEndpoint> endpoints,
        Func<string, CancellationToken, Task<IWindowsBleConnection>> connect,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var id = Select(endpoints);
        if (id is null)
        {
            return null;
        }

        var connection = await connect(id, cancellationToken);
        return await WindowsBleReportSource.OpenAsync(connection, cancellationToken, verifyModel: ShortcutRemote);
    }

    internal string? Select(IEnumerable<WindowsBleEndpoint> endpoints)
    {
        var matches = endpoints.Where(endpoint => endpoint.IsPaired && (ShortcutRemote
            ? string.Equals(endpoint.Name, "Shortcut Remote", StringComparison.OrdinalIgnoreCase)
            : endpoint.Name.Split(' ', '-', '_').Contains("ACK05", StringComparer.OrdinalIgnoreCase)))
            .Take(2).ToArray();
        if (matches.Length == 0)
        {
            return null;
        }
        if (matches.Length != 1)
        {
            throw new IOException("Multiple paired devices match. Cannot choose a BLE device safely.");
        }

        var match = matches[0];
        if (ShortcutRemote)
        {
            // A generic name must not redirect a running watch to a different endpoint.
            _shortcutRemoteId ??= match.Id;
            if (_shortcutRemoteId != match.Id)
            {
                throw new IOException("Shortcut Remote changed. Stop the Probe and check the device.");
            }
            if (!match.IsConnected)
            {
                throw new IOException("Connect Shortcut Remote in Windows before continuing.");
            }
        }

        return match.Id;
    }

    // Device Information Service, PnP ID: USB-IF source, vendor, product, product version.
    internal static bool MatchesAck05(ReadOnlySpan<byte> pnpId) =>
        pnpId.Length == 7 && pnpId[0] == 2 &&
        BinaryPrimitives.ReadUInt16LittleEndian(pnpId[1..]) == HidDeviceInfo.Ack05VendorId &&
        BinaryPrimitives.ReadUInt16LittleEndian(pnpId[3..]) == HidDeviceInfo.Ack05ProductId;
}
