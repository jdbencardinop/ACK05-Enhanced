# Install and run

ACK05 Enhanced is currently a source-build preview for Windows 10/11 x64. A
signed installer is not available yet.

## Requirements

- Windows 10 or Windows 11 x64
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- An ACK05 that Windows can expose through the vendor HID collection

Do not replace a driver, configure HidHide, change firmware, or re-pair the
device for this tool. The application does not perform those operations.

## Build and verify

From PowerShell in the repository root:

```powershell
dotnet restore .\Ack05Enhanced.sln
dotnet build .\Ack05Enhanced.sln -c Release --no-restore
dotnet run --project .\tests\Ack05Enhanced.SelfTest -c Release --no-build
```

The self-test does not require ACK05 hardware. A successful current run reports
`50/50 tests passed`.

## Start the editor

```powershell
dotnet run --project .\src\Ack05Enhanced.App -c Release
```

To open a known configuration on launch:

```powershell
dotnet run --project .\src\Ack05Enhanced.App -c Release -- .\examples\hardware-output-smoke.json
```

The editor starts with `Output OFF`. Editing the working draft does not access
the device. Switching to `Output ON` displays a confirmation before the documented ACK05
raw-mode command and Windows `SendInput` output can be used.

## Stop and recover

- Switch to `Output OFF` before closing when practical.
- Stop, disconnect, profile/config replacement, and normal process shutdown run
  the matching synthetic-key release path.
- If an unexpected output remains held after a process crash, press and release
  that physical modifier on a normal keyboard, then restart Windows if the state
  does not clear.
- The editor keeps a `.bak` beside an existing configuration when Save replaces
  it. Dirty working drafts are kept separately under Local App Data; startup
  offers Restore or Discard and always starts with output off.

## Current transport limits

- Direct Bluetooth source attribution is not established for every Windows path.
- The bundled USB receiver has not been hardware-tested in this project.
- XPPen input may still reach the foreground application; system-wide hiding is
  deliberately not configured automatically.

## macOS command-line preview

The macOS backend and `ack05` CLI are a source-build preview. The graphical
editor is Windows-only for now. macOS input and output have **not yet been
verified with ACK05 hardware**; follow the macOS hardware phase in
[TEST_PLAN.md](TEST_PLAN.md) before relying on it.

### Requirements

- macOS 12 or later (Apple silicon or Intel)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- An ACK05 connected by USB-C cable (receiver and Bluetooth are unverified)

### Build and verify

```bash
dotnet build src/Ack05Enhanced.MacCli -c Release
dotnet build tests/Ack05Enhanced.SelfTest -c Release
dotnet run --project tests/Ack05Enhanced.SelfTest -c Release --no-build
alias ack05="$PWD/src/Ack05Enhanced.MacCli/bin/Release/net8.0/ack05"
ack05 doctor
```

`doctor` creates every synthetic event type without posting it. If .NET is
installed outside `/usr/local/share/dotnet`, set `DOTNET_ROOT` to that folder
before running `ack05` directly.

### Permissions

macOS grants privacy permissions to the app that launches `ack05`, such as
Terminal, iTerm, or Ghostty:

- **Input Monitoring** lets `ack05` read the ACK05 vendor HID interface.
- **Accessibility** lets `ack05` post keyboard, media-key, and scroll events.

```bash
ack05 permissions            # show the current state
ack05 permissions --request  # show the macOS prompts if undecided
```

Enable the terminal in System Settings > Privacy & Security for both, then quit
and reopen the terminal.

### Run

```bash
ack05 list                    # read-only enumeration
ack05 monitor                 # read-only raw report capture
ack05 watch --enable-bitmask  # send the documented raw-mode command, then decode
ack05 run --config examples/hardware-output-smoke.json --enable-bitmask --allow-output
```

Press Ctrl+C to stop. Ctrl+C, SIGTERM, disconnect, and profile changes release
every synthetic key that is still held. `--allow-target-launch` separately
enables Open Target actions. Windows paths in a shared configuration fail with a
notification on macOS; URLs work on both systems.

