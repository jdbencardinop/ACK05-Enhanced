using Ack05Enhanced.Core;
using AppKit;
using CoreGraphics;
using Foundation;

namespace Ack05Enhanced.Mac;

/// <summary>Options for the development-only offscreen snapshot mode.</summary>
internal sealed record SnapshotOptions(
    string OutputPath,
    bool Dark,
    string Workspace,
    Ack05Control Control,
    Ack05Scope Scope,
    int Layer,
    string? ConfigPath,
    double Width,
    double Height)
{
    internal const string Usage =
        "usage: ACK05 Enhanced --snapshot <out.png> [--appearance light|dark] [--workspace Keymap|\"Tap & Hold\"|Combos|\"Radial Menus\"|Profiles] " +
        "[--select K1..K10|RollerClockwise|RollerCounterClockwise|RollerPress] [--scope shared|windows|macos] [--layer N] [--config file.json] [--size 1280x840]";

    /// <summary>Returns true for a valid snapshot request; sets <paramref name="error"/> for a malformed one.</summary>
    internal static bool TryParse(string[] args, out SnapshotOptions? options, out string? error)
    {
        options = null;
        error = null;
        var index = Array.IndexOf(args, "--snapshot");
        if (index < 0)
        {
            return false;
        }

        if (index + 1 >= args.Length)
        {
            error = Usage;
            return false;
        }

        string? Value(string name)
        {
            var at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        var workspace = Value("--workspace") ?? "Keymap";
        if (!Views.WorkbenchView.Workspaces.Contains(workspace))
        {
            error = $"Unknown workspace '{workspace}'.\n{Usage}";
            return false;
        }

        var control = Ack05Control.K1;
        if (Value("--select") is { } select && !Enum.TryParse(select, ignoreCase: true, out control))
        {
            error = $"Unknown control '{select}'.\n{Usage}";
            return false;
        }

        if (!Enum.TryParse<Ack05Scope>(Value("--scope") ?? "shared", true, out var scope) || !Enum.IsDefined(scope))
        {
            error = $"Invalid editing scope.\n{Usage}";
            return false;
        }
        var layer = int.TryParse(Value("--layer"), out var parsedLayer) ? parsedLayer : 0;
        var (width, height) = (1280.0, 840.0);
        if (Value("--size") is { } size)
        {
            var parts = size.Split('x');
            if (parts.Length != 2 || !double.TryParse(parts[0], out width) || !double.TryParse(parts[1], out height))
            {
                error = $"Invalid size '{size}'.\n{Usage}";
                return false;
            }
        }

        options = new SnapshotOptions(
            CommandLinePath.Resolve(args[index + 1]),
            string.Equals(Value("--appearance"), "dark", StringComparison.OrdinalIgnoreCase),
            workspace,
            control,
            scope,
            layer,
            Value("--config") is { } config ? CommandLinePath.Resolve(config) : null,
            width,
            height);
        return true;
    }
}

/// <summary>
/// Renders the editor offscreen to a PNG and exits. Development aid for reviewing the UI
/// without a display session or the ACK05; it never starts output.
/// </summary>
internal static class Snapshot
{
    internal static void Run(SnapshotOptions options)
    {
        var exitCode = 0;
        try
        {
            var document = options.ConfigPath is null
                ? Ack05EditorDocument.CreateDefault()
                : Ack05EditorDocument.Open(options.ConfigPath);
            var editor = new EditorWindow(new LiveController(), document);
            var window = editor.Window;
            window.Appearance = NSAppearance.GetAppearance(options.Dark ? NSAppearance.NameDarkAqua : NSAppearance.NameAqua);
            window.SetContentSize(new CGSize(options.Width, options.Height));
            editor.ShowWorkspace(options.Workspace);
            editor.SelectForSnapshot(options.Control, options.Layer, options.Scope);
            editor.SetStatus("Snapshot preview. Output is off.");

            var root = editor.RootView;
            root.Frame = new CGRect(0, 0, options.Width, options.Height);
            root.LayoutSubtreeIfNeeded();
            root.Display();
            Render(root, window.Appearance!, options.OutputPath);
            Console.WriteLine(options.OutputPath);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Snapshot failed: {exception}");
            exitCode = 1;
        }

        Environment.Exit(exitCode);
    }

    private static void Render(NSView view, NSAppearance appearance, string path)
    {
        NSBitmapImageRep? bitmap = null;
        appearance.PerformAsCurrentDrawingAppearance(() =>
        {
            bitmap = view.BitmapImageRepForCachingDisplayInRect(view.Bounds);
            if (bitmap is not null)
            {
                view.CacheDisplay(view.Bounds, bitmap);
            }
        });
        var png = bitmap?.RepresentationUsingTypeProperties(NSBitmapImageFileType.Png)
            ?? throw new InvalidOperationException("Could not render the PNG.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, png.ToArray());
    }
}

/// <summary>
/// The .NET macOS runtime changes the working directory to the app bundle before Main runs,
/// so relative command-line paths are resolved against the launching shell's PWD instead.
/// </summary>
internal static class CommandLinePath
{
    internal static string Resolve(string path)
    {
        if (Path.IsPathRooted(path))
        {
            return Path.GetFullPath(path);
        }

        var shellDirectory = Environment.GetEnvironmentVariable("PWD");
        return Path.GetFullPath(
            Directory.Exists(shellDirectory) ? Path.Combine(shellDirectory, path) : path);
    }
}
