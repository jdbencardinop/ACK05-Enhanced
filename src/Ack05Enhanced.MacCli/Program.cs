using Ack05Enhanced.Core;
using Ack05Enhanced.MacCli;
using Ack05Enhanced.MacOS;

if (!OperatingSystem.IsMacOS())
{
    Console.Error.WriteLine("ERROR: ack05 for macOS must run on macOS.");
    return 1;
}

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    var command = args.Length == 0 ? "help" : args[0].ToLowerInvariant();
    var options = args.Skip(1).ToArray();

    try
    {
        return command switch
        {
            "list" => ListDevices(options),
            "decode" => Decode(options),
            "validate-config" => await ValidateConfigAsync(options),
            "foreground" => ShowForegroundProcess(options),
            "permissions" => ShowPermissions(options),
            "doctor" => Doctor(options),
            "monitor" => await MonitorAsync(options),
            "watch" => await WatchAsync(options),
            "run" => await RunConfiguredAsync(options),
            "help" or "--help" or "-h" => ShowHelp(),
            _ => UnknownCommand(command),
        };
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine("Stopped.");
        return 0;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"ERROR: {exception.Message}");
        return 1;
    }
}

static int ListDevices(string[] options)
{
    if (options.Length > 1 || (options.Length == 1 && options[0] != "--all"))
    {
        Console.Error.WriteLine("list accepts only --all.");
        return 2;
    }

    var all = options.Length == 1;
    var devices = all
        ? MacHidDiscovery.EnumerateAllDevices()
        : MacHidDiscovery.EnumerateAck05Devices();
    if (devices.Count == 0)
    {
        Console.WriteLine(all
            ? "No HID interfaces found."
            : "No present ACK05 HID interfaces found (VID 28BD / PID 0202).");
        return 2;
    }

    for (var index = 0; index < devices.Count; index++)
    {
        var device = devices[index];
        Console.WriteLine($"[{index}] {device.Manufacturer ?? "?"} {device.Product ?? "?"}");
        Console.WriteLine($"    VID:PID      {device.VendorId:X4}:{device.ProductId:X4}");
        Console.WriteLine($"    Primary      {device.PrimaryUsagePage:X4}:{device.PrimaryUsage:X4}");
        Console.WriteLine($"    Usages       {string.Join(", ", device.Usages.Select(usage => $"{usage.UsagePage:X4}:{usage.Usage:X4}"))}");
        Console.WriteLine($"    Report bytes input={device.MaxInputReportSize} output={device.MaxOutputReportSize}");
        Console.WriteLine($"    Transport    {device.Transport ?? "?"}");
        Console.WriteLine($"    Location     {(device.LocationId is { } location ? $"0x{location:X}" : "?")}");
        if (device.IsAck05)
        {
            Console.WriteLine($"    Vendor raw   {(device.IsAck05VendorCollection ? "candidate" : "no")}");
        }
    }

    return 0;
}

static int Decode(string[] values)
{
    if (values.Length == 0)
    {
        Console.Error.WriteLine("decode requires hexadecimal bytes.");
        return 2;
    }

    var normalized = string.Concat(values)
        .Replace("0x", string.Empty, StringComparison.OrdinalIgnoreCase)
        .Replace("-", string.Empty)
        .Replace(":", string.Empty)
        .Replace(",", string.Empty)
        .Replace(" ", string.Empty);

    byte[] report;
    try
    {
        report = Convert.FromHexString(normalized);
    }
    catch (FormatException)
    {
        Console.Error.WriteLine("Invalid hexadecimal report.");
        return 2;
    }

    if (!TryDescribeReport(report, out var description))
    {
        Console.Error.WriteLine(description);
        return 3;
    }

    Console.WriteLine(description);
    return 0;
}

static bool TryDescribeReport(byte[] report, out string description)
{
    if (!Ack05RawReportDecoder.TryDecode(report, out var snapshot, out var error))
    {
        description = error ?? "Not an ACK05 raw report.";
        return false;
    }

    var held = Enum.GetValues<Ack05Button>()
        .Where(snapshot.IsHeld)
        .Select(button => button.ToString())
        .ToArray();
    description = $"Held: {(held.Length == 0 ? "none" : string.Join(", ", held))}; Roller: {snapshot.Roller}";
    return true;
}

static async Task<int> ValidateConfigAsync(string[] values)
{
    if (values.Length != 1)
    {
        Console.Error.WriteLine("validate-config requires exactly one JSON path.");
        return 2;
    }

    var configuration = await LoadConfigurationAsync(values[0]);
    Console.WriteLine(
        $"Valid schema v{configuration.SchemaVersion}: " +
        $"{configuration.Profiles.Length} profile(s), default={configuration.DefaultProfileId}");
    WarnUnsupportedKeys(configuration);
    return 0;
}

static async Task<Ack05Configuration> LoadConfigurationAsync(string path) =>
    Ack05ConfigurationJson.Deserialize(await File.ReadAllTextAsync(Path.GetFullPath(path)));

static void WarnUnsupportedKeys(Ack05Configuration configuration)
{
    var unsupported = MacKeyCodeMap.FindUnsupportedKeys(configuration);
    if (unsupported.Count > 0)
    {
        Console.WriteLine(
            $"WARNING: macOS cannot send {string.Join(", ", unsupported)}; those keys will be skipped.");
    }
}

static int ShowForegroundProcess(string[] values)
{
    if (values.Length != 0)
    {
        Console.Error.WriteLine("foreground accepts no options.");
        return 2;
    }

    var processName = new MacForegroundProcessProvider().GetForegroundProcessName();
    Console.WriteLine(processName is null
        ? "No foreground process was available."
        : $"Foreground process: {processName}");
    return processName is null ? 2 : 0;
}

static int ShowPermissions(string[] options)
{
    if (options.Length > 1 || (options.Length == 1 && options[0] != "--request"))
    {
        Console.Error.WriteLine("permissions accepts only --request.");
        return 2;
    }

    if (options.Length == 1)
    {
        Console.WriteLine("Requesting permissions; macOS shows a prompt only if you have not decided yet.");
        MacPermissions.RequestInputMonitoring();
        MacPermissions.RequestAccessibility();
    }

    var inputMonitoring = MacPermissions.InputMonitoring;
    var accessibility = MacPermissions.Accessibility;
    Console.WriteLine($"Input Monitoring (read ACK05 reports):  {inputMonitoring}");
    Console.WriteLine($"Accessibility    (send keys/media/wheel): {accessibility}");
    Console.WriteLine("macOS grants these to the app that runs ack05 (for example your terminal).");
    if (inputMonitoring != MacPermissionState.Granted || accessibility != MacPermissionState.Granted)
    {
        Console.WriteLine("Grant them in System Settings > Privacy & Security, then restart the terminal.");
        return 2;
    }

    return 0;
}

static int Doctor(string[] options)
{
    if (options.Length != 0)
    {
        Console.Error.WriteLine("doctor accepts no options.");
        return 2;
    }

    Console.WriteLine("Checking native bindings; no events are posted and no device is opened.");
    var failed = 0;
    foreach (var result in MacEventSelfCheck.Run())
    {
        Console.WriteLine($"{(result.Passed ? "OK  " : "FAIL")} {result.Name}: {result.Detail}");
        failed += result.Passed ? 0 : 1;
    }

    Console.WriteLine($"Input Monitoring: {MacPermissions.InputMonitoring}");
    Console.WriteLine($"Accessibility:    {MacPermissions.Accessibility}");
    return failed == 0 ? 0 : 1;
}

static async Task<int> MonitorAsync(string[] options)
{
    var unknown = options.Where(option => option != "--enable-bitmask").ToArray();
    if (unknown.Length > 0)
    {
        Console.Error.WriteLine($"Unknown monitor option: {string.Join(", ", unknown)}");
        return 2;
    }

    var enableBitmask = options.Contains("--enable-bitmask");
    PrintBitmaskNotice(enableBitmask);
    using var cancellation = CreateStopToken();
    await using var source = await new MacHidAck05ReportSourceFactory(enableBitmask)
        .TryOpenAsync(cancellation.Token);
    if (source is null)
    {
        Console.Error.WriteLine("No ACK05 vendor HID collection (FF0A:0001) is present.");
        return 2;
    }

    Console.WriteLine("Reading reports; press Ctrl+C to stop.");
    var buffer = new byte[Math.Max(64, source.InputReportLength)];
    while (true)
    {
        var length = await source.ReadAsync(buffer, cancellation.Token);
        if (length == 0)
        {
            Console.WriteLine("ACK05 disconnected.");
            return 0;
        }

        var report = buffer[..length];
        var decoded = TryDescribeReport(report, out var description) ? $"  {description}" : string.Empty;
        Console.WriteLine($"{Convert.ToHexString(report)}{decoded}");
    }
}

static async Task<int> WatchAsync(string[] options)
{
    var unknown = options.Where(option => option != "--enable-bitmask").ToArray();
    if (unknown.Length > 0)
    {
        Console.Error.WriteLine($"Unknown watch option: {string.Join(", ", unknown)}");
        return 2;
    }

    var enableBitmask = options.Contains("--enable-bitmask");
    PrintBitmaskNotice(enableBitmask);
    using var cancellation = CreateStopToken();
    var service = new Ack05InputService(
        new MacHidAck05ReportSourceFactory(enableBitmask),
        new ConsoleAck05InputSink());
    await service.RunAsync(cancellation.Token);
    return 0;
}

static async Task<int> RunConfiguredAsync(string[] options)
{
    string? configPath = null;
    var enableBitmask = false;
    var allowOutput = false;
    var allowTargetLaunch = false;

    for (var index = 0; index < options.Length; index++)
    {
        switch (options[index])
        {
            case "--config" when index + 1 < options.Length:
                configPath = options[++index];
                break;
            case "--enable-bitmask":
                enableBitmask = true;
                break;
            case "--allow-output":
                allowOutput = true;
                break;
            case "--allow-target-launch":
                allowTargetLaunch = true;
                break;
            default:
                Console.Error.WriteLine($"Unknown or incomplete run option: {options[index]}");
                return 2;
        }
    }

    if (configPath is null || !enableBitmask || !allowOutput)
    {
        Console.Error.WriteLine("run requires --config <path> --enable-bitmask --allow-output.");
        Console.Error.WriteLine(
            "Both device raw-mode output and macOS synthetic input must be explicitly enabled.");
        return 2;
    }

    var configuration = await LoadConfigurationAsync(configPath);
    var profile = new Ack05ProfileSelector(configuration).Select(processName: null);

    Console.WriteLine("WARNING: configured run sends the documented ACK05 raw-mode command");
    Console.WriteLine("         and posts macOS keyboard, media-key, and scroll events.");
    Console.WriteLine(allowTargetLaunch
        ? "WARNING: configured Open Target actions may open applications, files, folders, or URLs."
        : "Open Target actions are disabled; add --allow-target-launch to enable them.");
    Console.WriteLine($"Config: {Path.GetFullPath(configPath)}");
    Console.WriteLine($"Default profile: {profile.Id} ({profile.Name})");
    WarnUnsupportedKeys(configuration);
    if (MacPermissions.InputMonitoring != MacPermissionState.Granted)
    {
        Console.WriteLine("WARNING: Input Monitoring is not granted; the ACK05 cannot be opened. Run 'ack05 permissions'.");
    }

    if (MacPermissions.Accessibility != MacPermissionState.Granted)
    {
        Console.WriteLine("WARNING: Accessibility is not granted; macOS will drop synthetic events. Run 'ack05 permissions'.");
    }

    using var cancellation = CreateStopToken();
    var injector = new CGEventInputInjector();
    injector.UnsupportedKey += key => Console.WriteLine($"skipped {key}: not available on macOS");
    await using var runtime = MacAck05Runtime.Create(allowTargetLaunch, injector);
    runtime.StatusChanged += status => Console.WriteLine(
        status.Message is null ? $"status: {status.State}" : $"status: {status.State} - {status.Message}");
    runtime.Notification += message => Console.WriteLine($"notice: {message}");
    runtime.RadialMenuChanged += menu => Console.WriteLine(menu.IsOpen
        ? $"radial menu {menu.Name}: {menu.Labels.ElementAtOrDefault(menu.SelectedIndex) ?? "none"}"
        : $"radial menu {menu.Name} closed");

    await runtime.StartAsync(configuration, cancellation.Token);
    try
    {
        await Task.Delay(Timeout.Infinite, cancellation.Token);
    }
    catch (OperationCanceledException)
    {
    }

    await runtime.StopAsync();
    Console.WriteLine("Stopped; all synthetic keys were released.");
    return 0;
}

static void PrintBitmaskNotice(bool enableBitmask)
{
    if (enableBitmask)
    {
        Console.WriteLine("WARNING: --enable-bitmask writes only the documented ACK05 command");
        Console.WriteLine("         02-B0-04-00... to the vendor HID collection after each connection.");
    }
    else
    {
        Console.WriteLine("Read-only: no command will be sent to the device.");
    }
}

static StopSignal CreateStopToken() => new();

static int ShowHelp()
{
    Console.WriteLine("ACK05 Enhanced for macOS");
    Console.WriteLine("  list [--all]                      list ACK05 HID interfaces (--all: every HID device)");
    Console.WriteLine("  decode <hex bytes>                decode a captured raw report");
    Console.WriteLine("  validate-config <json path>       validate config and report keys macOS cannot send");
    Console.WriteLine("  foreground                        show the frontmost app's process name");
    Console.WriteLine("  permissions [--request]           show or request Input Monitoring/Accessibility");
    Console.WriteLine("  doctor                            check native bindings without posting events");
    Console.WriteLine("  monitor [--enable-bitmask]        print raw reports from one connection");
    Console.WriteLine("  watch [--enable-bitmask]          reconnecting decoded input monitor");
    Console.WriteLine("  run --config <path> --enable-bitmask --allow-output [--allow-target-launch]");
    Console.WriteLine("                                    run the keymap; target launch is separately opt-in");
    return 0;
}

static int UnknownCommand(string command)
{
    Console.Error.WriteLine($"Unknown command: {command}");
    return 2;
}
