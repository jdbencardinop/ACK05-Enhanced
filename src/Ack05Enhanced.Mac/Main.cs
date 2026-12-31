using AppKit;

namespace Ack05Enhanced.Mac;

internal static class Program
{
    private static void Main(string[] args)
    {
        NSApplication.Init();
        var app = NSApplication.SharedApplication;
        app.Delegate = new AppDelegate(args);
        app.Run();
    }
}
