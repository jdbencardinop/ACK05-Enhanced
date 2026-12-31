using System.Runtime.InteropServices;
using Ack05Enhanced.Core;
using Ack05Enhanced.Windows;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using Configuration = Windows.Devices.Bluetooth.GenericAttributeProfile.GattClientCharacteristicConfigurationDescriptorValue;

namespace Ack05Enhanced.Probe;

internal sealed class WindowsBleReportSourceFactory : IAck05ReportSourceFactory
{
    public async ValueTask<IAck05ReportSource?> TryOpenAsync(CancellationToken cancellationToken)
    {
        var paired = await DeviceInformation.FindAllAsync(
            BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)).AsTask(cancellationToken);
        var candidates = paired.Where(info => info.Pairing.IsPaired &&
            info.Name.Split(' ', '-', '_').Contains("ACK05", StringComparer.OrdinalIgnoreCase)).ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }
        if (candidates.Length != 1)
        {
            throw new IOException("Multiple paired ACK05 devices. Cannot choose a BLE device safely.");
        }

        var connection = await WindowsGattConnection.ConnectAsync(candidates[0].Id, cancellationToken);
        return await WindowsBleReportSource.OpenAsync(connection, cancellationToken);
    }
}

internal sealed class WindowsGattConnection : IWindowsBleConnection
{
    private readonly BluetoothLEDevice _device;
    private readonly GattDeviceService _service;
    private readonly GattCharacteristic _acknowledgement;
    private readonly GattCharacteristic _state;
    private readonly Stack<GattCharacteristic> _enabled = new();

    private WindowsGattConnection(BluetoothLEDevice device, GattDeviceService service,
        GattCharacteristic acknowledgement, GattCharacteristic state)
    {
        _device = device;
        _service = service;
        _acknowledgement = acknowledgement;
        _state = state;
        device.ConnectionStatusChanged += ConnectionChanged;
    }

    public event Action<ushort, ReadOnlyMemory<byte>>? Notification;
    public event Action<Exception?>? Closed;

    internal static async Task<WindowsGattConnection> ConnectAsync(
        string deviceId, CancellationToken cancellationToken)
    {
        var device = await BluetoothLEDevice.FromIdAsync(deviceId).AsTask(cancellationToken)
            ?? throw new IOException("Cannot access the paired ACK05 Bluetooth device.");
        IReadOnlyList<GattDeviceService>? services = null;
        try
        {
            var result = await device.GetGattServicesForUuidAsync(
                BluetoothUuidHelper.FromShortId(Ack05BleProtocol.Service),
                BluetoothCacheMode.Uncached).AsTask(cancellationToken);
            services = result.Services;
            Check(result.Status, "find the ACK05 service");
            if (services.Count != 1)
            {
                throw new IOException("Expected one ACK05 Bluetooth service.");
            }

            var characteristics = await services[0].GetCharacteristicsAsync(
                BluetoothCacheMode.Uncached).AsTask(cancellationToken);
            Check(characteristics.Status, "discover notification channels");
            GattCharacteristic Find(ushort id)
            {
                var matches = characteristics.Characteristics
                    .Where(c => c.Uuid == BluetoothUuidHelper.FromShortId(id)).ToArray();
                if (matches.Length != 1 ||
                    !matches[0].CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify))
                {
                    throw new IOException("Missing or ambiguous ACK05 Bluetooth notification channel.");
                }
                return matches[0];
            }

            return new WindowsGattConnection(device, services[0],
                Find(Ack05BleProtocol.Acknowledgement), Find(Ack05BleProtocol.State));
        }
        catch
        {
            foreach (var service in services ?? [])
            {
                service.Dispose();
            }
            device.Dispose();
            throw;
        }
    }

    public async ValueTask SubscribeAsync(ushort characteristic, CancellationToken cancellationToken)
    {
        var channel = characteristic switch
        {
            Ack05BleProtocol.Acknowledgement => _acknowledgement,
            Ack05BleProtocol.State => _state,
            _ => throw new ArgumentOutOfRangeException(nameof(characteristic)),
        };
        var previous = await channel.ReadClientCharacteristicConfigurationDescriptorAsync()
            .AsTask(cancellationToken);
        Check(previous.Status, "read the notification setting");
        if (previous.ClientCharacteristicConfigurationDescriptor is not (Configuration.None or Configuration.Notify))
        {
            throw new IOException("Cannot replace an existing Bluetooth indication subscription.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (characteristic == Ack05BleProtocol.State)
        {
            channel.ValueChanged += StateChanged;
        }
        else
        {
            channel.ValueChanged += Acknowledged;
        }
        if (previous.ClientCharacteristicConfigurationDescriptor == Configuration.None)
        {
            // Finish an in-flight write even on cancellation so cleanup knows what to restore.
            var status = await channel.WriteClientCharacteristicConfigurationDescriptorAsync(
                Configuration.Notify);
            Check(status, "enable notifications");
            _enabled.Push(channel);
        }
        if (_device.ConnectionStatus != BluetoothConnectionStatus.Connected)
        {
            throw new IOException("Bluetooth device disconnected during setup.");
        }
    }

    private void ConnectionChanged(BluetoothLEDevice sender, object args)
    {
        try
        {
            if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
            {
                Closed?.Invoke(null);
            }
        }
        catch (Exception exception) when (exception is COMException or ObjectDisposedException)
        {
            Closed?.Invoke(new IOException("Lost the Bluetooth connection.", exception));
        }
    }

    private static void Acknowledged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        // Acknowledgements must be subscribed on some revisions, but never carry input.
    }

    private void StateChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        try
        {
            using var reader = DataReader.FromBuffer(args.CharacteristicValue);
            var data = new byte[reader.UnconsumedBufferLength];
            reader.ReadBytes(data);
            Notification?.Invoke(Ack05BleProtocol.State, data);
        }
        catch (Exception exception) when (exception is COMException or ObjectDisposedException)
        {
            Closed?.Invoke(new IOException("Could not read a Bluetooth notification.", exception));
        }
    }

    public async ValueTask DisposeAsync()
    {
        var failures = new List<Exception>();
        try
        {
            _device.ConnectionStatusChanged -= ConnectionChanged;
            _state.ValueChanged -= StateChanged;
            _acknowledgement.ValueChanged -= Acknowledged;
            while (_enabled.TryPop(out var channel))
            {
                if (_device.ConnectionStatus != BluetoothConnectionStatus.Connected)
                {
                    Console.Error.WriteLine("Bluetooth disconnected before notification settings could be restored.");
                    break;
                }

                try
                {
                    var status = await channel.WriteClientCharacteristicConfigurationDescriptorAsync(
                        Configuration.None);
                    Check(status, "disable notifications");
                }
                catch (Exception exception) when (exception is IOException or COMException or
                    UnauthorizedAccessException or InvalidOperationException)
                {
                    failures.Add(exception);
                }
            }
        }
        finally
        {
            _service.Dispose();
            _device.Dispose();
        }

        if (failures.Count != 0)
        {
            // The input service does not publish a disconnect message during Ctrl+C shutdown.
            Console.Error.WriteLine("Could not restore all Bluetooth notification settings.");
            throw new AggregateException("Could not restore Bluetooth notification settings.", failures);
        }
    }

    private static void Check(GattCommunicationStatus status, string operation)
    {
        if (status != GattCommunicationStatus.Success)
        {
            throw new IOException($"Could not {operation}: {status}.");
        }
    }
}
