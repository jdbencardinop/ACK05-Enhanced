using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS;
using AppKit;
using CoreBluetooth;
using CoreFoundation;
using Foundation;
using ObjCRuntime;

namespace Ack05Enhanced.Mac;

/// <summary>Separate lifecycle: no editor, profiles, injector or live runtime.</summary>
[Register("BleObserverDelegate")]
internal sealed class BleObserverDelegate : NSApplicationDelegate
{
    private MacBleObservation? _observation;
    private NSTimer? _deadline;

    public override void DidFinishLaunching(NSNotification notification)
    {
        NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Prohibited;
        Console.WriteLine("Observing one connected ACK05 for up to 30 seconds. Output OFF. Standard HID keys may still fire.");
        var link = new CoreBluetoothLink(Finish);
        _observation = new MacBleObservation(link, Console.WriteLine);
        _deadline = NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(30), _ => _observation.Dispose());
        link.Start(_observation);
    }

    public override void WillTerminate(NSNotification notification) => _observation?.Dispose();

    private void Finish()
    {
        _deadline?.Invalidate();
        var observation = _observation!;
        Console.WriteLine($"Notifications: 0002={observation.Acknowledgements}, 0003={observation.StateNotifications}.");
        Console.WriteLine($"0003: ignored={observation.IgnoredStates}, early snapshots={observation.EarlySnapshots}, " +
            $"streaming snapshots={observation.Frames}, session ends={observation.SessionEnds}.");
        Console.WriteLine($"Input transitions (Down/Up/Pulse): {observation.Transitions}.");
        Console.WriteLine($"Raw state frames: {observation.Frames}.");
        if (observation.Error is { } error)
        {
            Console.Error.WriteLine(error);
        }
        else if (observation.Frames == 0)
        {
            Console.Error.WriteLine("No raw input verified. This diagnostic does not enable vendor mode.");
        }

        var result = observation.Error is not null ? 2 : observation.Frames == 0 ? 1 : 0;
        DispatchQueue.MainQueue.DispatchAsync(() => Environment.Exit(result));
    }
}

internal sealed class CoreBluetoothLink(Action finished) : IMacBleLink
{
    private readonly CBUUID _serviceId = CBUUID.FromPartial(Ack05BleProtocol.Service);
    private readonly CBUUID _ackId = CBUUID.FromPartial(Ack05BleProtocol.Acknowledgement);
    private readonly CBUUID _stateId = CBUUID.FromPartial(Ack05BleProtocol.State);
    private CBCentralManager _central = null!;
    private MacBleObservation _session = null!;
    private CBPeripheral? _device;
    private CBService? _service;
    private CBCharacteristic? _ack;
    private CBCharacteristic? _state;
    private bool _requestedConnection;

    internal void Start(MacBleObservation session)
    {
        _session = session;
        _central = new CBCentralManager(DispatchQueue.MainQueue);
        _central.UpdatedState += (_, _) => PowerChanged();
        _central.ConnectedPeripheral += (_, e) =>
        {
            if (e.Peripheral == _device)
            {
                _session.Connected();
            }
        };
        _central.FailedToConnectPeripheral += (_, _) => _session.Fail("Bluetooth connection failed.");
        _central.DisconnectedPeripheral += (_, _) => Disconnected();
        _central.DidDisconnectPeripheral += (_, _) => Disconnected();
    }

    private void Disconnected() => _session.Fail("Bluetooth disconnected.");

    private void PowerChanged()
    {
        if (_session.Ended)
        {
            return;
        }

        var state = _central.State;
        if (_device is null && state is CBManagerState.Unknown or CBManagerState.Resetting)
        {
            return;
        }

        if (state != CBManagerState.PoweredOn)
        {
            _session.Fail($"Bluetooth unavailable: {state}.");
            return;
        }

        if (_device is not null)
        {
            return;
        }

        var devices = _central.RetrieveConnectedPeripherals([_serviceId]);
        _device = devices.Length == 1 ? devices[0] : null;
        _session.Found(devices.Length, _device?.Name);
    }

    public void Connect()
    {
        _requestedConnection = true;
        _central.ConnectPeripheral(_device!, new PeripheralConnectionOptions());
    }

    public void Discover()
    {
        _device!.DiscoveredService += (_, e) => ServicesDiscovered(e.Error);
        _device.DiscoveredCharacteristics += (_, e) => CharacteristicsDiscovered(e.Service, e.Error);
        _device.ModifiedServices += (_, _) => _session.Fail("Bluetooth services changed.");
        _device.UpdatedNotificationState += (_, e) => NotificationChanged(e.Characteristic, e.Error);
        _device.UpdatedCharacterteristicValue += (_, e) =>
        {
            if (_session.Ended)
            {
                return;
            }

            if (e.Characteristic == _ack && e.Error is null)
            {
                // Count successful updates without reading the acknowledgement payload.
                _session.Received(Ack05BleProtocol.Acknowledgement, []);
            }
            else if (e.Characteristic == _state)
            {
                if (e.Error is not null)
                {
                    _session.Fail("Bluetooth notification failed.");
                    return;
                }

                _session.Received(Ack05BleProtocol.State, e.Characteristic.Value?.ToArray() ?? []);
            }
        };
        _device.DiscoverServices([_serviceId]);
    }

    private void ServicesDiscovered(NSError? error)
    {
        if (_session.Ended || _service is not null)
        {
            return;
        }

        var matches = _device!.Services?.Where(s => s.UUID.Equals(_serviceId)).ToArray();
        if (error is not null || matches is not [var service])
        {
            _session.Fail("Expected one FFE0 service.");
            return;
        }

        _service = service;
        _device.DiscoverCharacteristics([_ackId, _stateId], service);
    }

    private void CharacteristicsDiscovered(CBService service, NSError? error)
    {
        if (_session.Ended || service != _service || _ack is not null)
        {
            return;
        }

        var channels = service.Characteristics ?? [];
        if (error is not null ||
            channels.Where(c => c.UUID.Equals(_ackId)).ToArray() is not [var ack] ||
            channels.Where(c => c.UUID.Equals(_stateId)).ToArray() is not [var state] ||
            !ack.Properties.HasFlag(CBCharacteristicProperties.Notify) ||
            !state.Properties.HasFlag(CBCharacteristicProperties.Notify))
        {
            _session.Fail("Expected one notifying characteristic each for 0002 and 0003.");
            return;
        }

        _ack = ack;
        _state = state;
        _session.CharacteristicsReady();
    }

    public void Subscribe(ushort characteristic) =>
        _device!.SetNotifyValue(true, characteristic == Ack05BleProtocol.Acknowledgement ? _ack! : _state!);

    private void NotificationChanged(CBCharacteristic channel, NSError? error)
    {
        if (_session.Ended || (channel != _ack && channel != _state))
        {
            return;
        }

        if (error is not null || !channel.IsNotifying)
        {
            _session.Fail("Bluetooth subscription failed or stopped.");
            return;
        }

        _session.Subscribed(channel == _ack ? Ack05BleProtocol.Acknowledgement : Ack05BleProtocol.State);
    }

    public void Dispose()
    {
        if (_requestedConnection && _device is not null && _central.State == CBManagerState.PoweredOn)
        {
            _central.CancelPeripheralConnection(_device);
        }

        _central.Dispose();
        finished();
    }
}
