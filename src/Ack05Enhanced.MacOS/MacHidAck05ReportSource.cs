using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Channels;
using Ack05Enhanced.Core;
using Ack05Enhanced.MacOS.Native;

namespace Ack05Enhanced.MacOS;

[SupportedOSPlatform("macos")]
public sealed class MacHidAck05ReportSourceFactory : IAck05ReportSourceFactory
{
    private readonly bool _enableBitmask;

    public MacHidAck05ReportSourceFactory(bool enableBitmask)
    {
        _enableBitmask = enableBitmask;
    }

    public async ValueTask<IAck05ReportSource?> TryOpenAsync(
        CancellationToken cancellationToken)
    {
        IntPtr device;
        MacHidDeviceInfo info;
        using (var matched = MacHidDiscovery.CopyMatchingDevices(
            vendorCollectionOnly: true,
            allDevices: false))
        {
            var candidates = matched.Devices
                .Select(candidate => (Device: candidate, Info: MacHidDiscovery.ReadInfo(candidate)))
                .Where(candidate => candidate.Info.IsAck05VendorCollection)
                .ToArray();
            if (candidates.Length == 0)
            {
                return null;
            }

            if (candidates.Length > 1)
            {
                throw new InvalidOperationException(
                    "Multiple ACK05 vendor collections found; disconnect extra devices first.");
            }

            (device, info) = candidates[0];
            CoreFoundation.CFRetain(device);
        }

        var source = new MacHidAck05ReportSource(device, info, _enableBitmask);
        try
        {
            await source.StartAsync(cancellationToken);
            return source;
        }
        catch
        {
            await source.DisposeAsync();
            throw;
        }
    }
}

/// <summary>
/// Reads ACK05 input reports through IOHIDDevice on a dedicated run-loop
/// thread. The thread owns every native resource and releases them itself, so
/// callbacks can never observe freed memory.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class MacHidAck05ReportSource : IAck05ReportSource
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

    private readonly IntPtr _device;
    private readonly MacHidDeviceInfo _info;
    private readonly bool _enableBitmask;
    private readonly Channel<byte[]> _reports = Channel.CreateUnbounded<byte[]>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly TaskCompletionSource _opened =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private volatile bool _stopRequested;
    private volatile bool _removed;
    private int _disposed;

    internal MacHidAck05ReportSource(IntPtr retainedDevice, MacHidDeviceInfo info, bool enableBitmask)
    {
        _device = retainedDevice;
        _info = info;
        _enableBitmask = enableBitmask;
        InputReportLength = Math.Max(info.MaxInputReportSize, 32);
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "ACK05 macOS HID",
        };
    }

    public int InputReportLength { get; }

    internal Task StartAsync(CancellationToken cancellationToken)
    {
        _thread.Start();
        return _opened.Task.WaitAsync(cancellationToken);
    }

    public async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        while (await _reports.Reader.WaitToReadAsync(cancellationToken))
        {
            if (_reports.Reader.TryRead(out var report))
            {
                var length = Math.Min(report.Length, buffer.Length);
                report.AsSpan(0, length).CopyTo(buffer.Span);
                return length;
            }
        }

        return 0;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stopRequested = true;
        _reports.Writer.TryComplete();
        if (_thread.ThreadState != ThreadState.Unstarted)
        {
            await Task.Run(() => _thread.Join(ShutdownTimeout)).ConfigureAwait(false);
        }
        else
        {
            CoreFoundation.CFRelease(_device);
        }
    }

    private unsafe void Run()
    {
        var handle = GCHandle.Alloc(this);
        var context = GCHandle.ToIntPtr(handle);
        var bufferLength = Math.Max(InputReportLength, 64);
        var buffer = (byte*)NativeMemory.AllocZeroed((nuint)bufferLength);
        var runLoop = CoreFoundation.CFRunLoopGetCurrent();
        var mode = CoreFoundation.RunLoopDefaultMode;
        var opened = false;
        var scheduled = false;
        try
        {
            var result = IOKit.IOHIDDeviceOpen(_device, 0);
            if (result != IOKit.ReturnSuccess)
            {
                throw new IOException(
                    $"Could not open the ACK05 vendor collection: {IOKit.DescribeReturn(result)}");
            }

            opened = true;
            IOKit.IOHIDDeviceRegisterInputReportCallback(
                _device,
                buffer,
                bufferLength,
                &OnInputReport,
                context);
            IOKit.IOHIDDeviceRegisterRemovalCallback(_device, &OnRemoved, context);
            IOKit.IOHIDDeviceScheduleWithRunLoop(_device, runLoop, mode);
            scheduled = true;

            if (_enableBitmask)
            {
                SendBitmaskMode();
            }

            _opened.TrySetResult();
            while (!_stopRequested && !_removed)
            {
                if (CoreFoundation.CFRunLoopRunInMode(mode, 0.25, 0) ==
                    CoreFoundation.RunLoopRunFinished)
                {
                    Thread.Sleep(50);
                }
            }
        }
        catch (Exception exception)
        {
            _opened.TrySetException(exception);
            _reports.Writer.TryComplete(exception);
        }
        finally
        {
            if (opened)
            {
                // IOKit matches callback entries by context, so unregister with the registered context.
                IOKit.IOHIDDeviceRegisterInputReportCallback(_device, buffer, bufferLength, null, context);
                IOKit.IOHIDDeviceRegisterRemovalCallback(_device, null, context);
            }

            if (scheduled)
            {
                IOKit.IOHIDDeviceUnscheduleFromRunLoop(_device, runLoop, mode);
            }

            if (opened)
            {
                IOKit.IOHIDDeviceClose(_device, 0);
            }

            CoreFoundation.CFRelease(_device);
            NativeMemory.Free(buffer);
            handle.Free();
            _opened.TrySetException(new ObjectDisposedException(nameof(MacHidAck05ReportSource)));
            _reports.Writer.TryComplete();
        }
    }

    private unsafe void SendBitmaskMode()
    {
        var command = MacAck05Commands.CreateBitmaskModeReport(_info.MaxOutputReportSize);
        fixed (byte* report = command)
        {
            var result = IOKit.IOHIDDeviceSetReport(
                _device,
                IOKit.ReportTypeOutput,
                MacAck05Commands.ReportId,
                report,
                command.Length);
            if (result != IOKit.ReturnSuccess)
            {
                throw new IOException(
                    $"Could not enable ACK05 raw mode: {IOKit.DescribeReturn(result)}");
            }
        }
    }

    [UnmanagedCallersOnly]
    private static unsafe void OnInputReport(
        IntPtr context,
        int result,
        IntPtr sender,
        int type,
        uint reportId,
        byte* report,
        nint reportLength)
    {
        try
        {
            if (result != IOKit.ReturnSuccess || report is null || reportLength <= 0 ||
                GCHandle.FromIntPtr(context).Target is not MacHidAck05ReportSource source)
            {
                return;
            }

            // Never drop reports: losing a release would leave a key held.
            source._reports.Writer.TryWrite(new ReadOnlySpan<byte>(report, (int)reportLength).ToArray());
        }
        catch
        {
            // Exceptions must not unwind into IOKit.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnRemoved(IntPtr context, int result, IntPtr sender)
    {
        try
        {
            if (GCHandle.FromIntPtr(context).Target is MacHidAck05ReportSource source)
            {
                source._removed = true;
                source._reports.Writer.TryComplete();
            }
        }
        catch
        {
            // Exceptions must not unwind into IOKit.
        }
    }
}
