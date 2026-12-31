using AppKit;

namespace Ack05Enhanced.Mac;

internal static class Program
{
    private static void Main(string[] args)
    {
        NSApplication.Init();
        var app = NSApplication.SharedApplication;
        if (args.Contains("--ble-observe") && args.Length != 1)
        {
            Console.Error.WriteLine("--ble-observe must be used alone.");
            Environment.ExitCode = 2;
            return;
        }

        NSApplicationDelegate lifecycle = args is ["--ble-observe"]
            ? new BleObserverDelegate()
            : new AppDelegate(args);
        app.Delegate = lifecycle;
        app.Run();
        GC.KeepAlive(lifecycle);
    }
}
