# Install and run

ACK05 Enhanced is a source-build preview for Windows and [macOS](#macos-preview).
A signed installer is not available yet. Use a stable .NET 11 SDK on both systems.

## Requirements

- Windows 10 or Windows 11 x64 (the diagnostic Probe targets Windows 10 version 1809 or later)
- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- For editor output, an ACK05 that Windows can expose through the vendor HID collection

Do not replace a driver, configure HidHide, change firmware, or re-pair the
device for this tool. The application does not perform those operations.

## Build and verify

From PowerShell in the repository root:

```powershell
dotnet restore .\Ack05Enhanced.sln
dotnet build .\Ack05Enhanced.sln -c Release --no-restore
dotnet run --project .\tests\Ack05Enhanced.SelfTest -c Release --no-build
```

The self-test does not require ACK05 hardware.

## Experimental Windows Bluetooth diagnostic

The Probe can watch Bluetooth LE notifications from one already paired remote.
The editor still uses HID. This diagnostic **writes notification settings**.
It does not pair devices, enable vendor mode, launch targets or inject input.
Default shortcuts from the remote may still reach the foreground app.

Unplug the USB cable and receiver for a Bluetooth-only test. Check the name in
**Settings > Bluetooth & devices**. Only run the matching command if you
intend to subscribe.

**Name contains `ACK05`** as a separate word (spaces, hyphens or underscores):

```powershell
dotnet run --project .\src\Ack05Enhanced.Probe -c Release -- ble-watch --subscribe
```

**Name is exactly `Shortcut Remote`** and Windows shows **Connected**:

```powershell
dotnet run --project .\src\Ack05Enhanced.Probe -c Release -- ble-watch --subscribe --shortcut-remote
```

The second command opens the matching device to check its Bluetooth services
and read its Plug and Play (PnP) ID. It will not subscribe unless the model
matches the ACK05. It repeats this check on reconnect and refuses to switch
to a different device. Not all remotes may expose this information.

Each command requires one paired device matching its name rule, with the
expected service and notification channels. Neither tries the other name.
If the name is different, stop. If the Probe keeps reporting a setup error,
press Ctrl+C and record the reason without device identifiers.

If the remote streams state, expect Down/Up events for keys and Roller Press,
and one Pulse per reported dial step.
Some revisions may require a vendor command that this diagnostic never sends.
A connection alone does not confirm working input.

On disconnect or Ctrl+C, each connected session prints a `BLE session:` summary.
`acknowledgements` and `state` count notifications separately. `state` is the
sum of `ignored`, `snapshots` and `session ends`. If `state` is zero, no state
notifications reached the decoder. If all were ignored, notifications arrived
but none carried recognized input. Repeated unchanged snapshots can produce
zero `physical transitions`. This last count includes delivered key presses,
releases and dial pulses, not cleanup releases printed when a session stops.

Press Ctrl+C to stop reconnecting. On clean shutdown, the Probe attempts to
restore the notification settings it changed while the device is connected.
Restoration is not guaranteed after a disconnect or a forced exit.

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

## macOS preview

The macOS keymap editor, backend, and `ack05` CLI are a source-build preview.
macOS input and output have **not yet been verified with ACK05 hardware**;
follow the macOS hardware phase in [TEST_PLAN.md](TEST_PLAN.md) before relying
on it.

### Keymap editor app

The .NET 11 AppKit workload requires a deployment target of macOS 14 or later.
Use a [supported macOS version](https://github.com/dotnet/core/blob/main/release-notes/11.0/supported-os.md), the
[.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0), Xcode, and the
.NET macOS workload.

```bash
dotnet workload install macos
dotnet build src/Ack05Enhanced.Mac -c Release
open "src/Ack05Enhanced.Mac/bin/Release/net11.0-macos/ACK05 Enhanced.app"
```

The workload version names the Xcode it needs: `dotnet workload list` showing
`macos 27.3.x` requires Xcode 27.3 or newer. An older Xcode fails with
"introduced in macOS 27" errors. If the build reports that Xcode is newer than
the workload expects, add `-p:ValidateXcodeVersion=false`. The app opens the last configuration, or pass an
absolute path: `open -a "<path>/ACK05 Enhanced.app" --args "$PWD/examples/media-controls.json"`.

- Output starts OFF. Turning it ON asks once for confirmation, then for **Input
  Monitoring** and **Accessibility**. These are granted to *ACK05 Enhanced*
  itself, not the terminal. If output still does not start after enabling them,
  quit and reopen the app.
- Local builds are ad-hoc signed, so macOS may ask again after a rebuild. If a
  permission looks enabled but output does not start, remove the old *ACK05
  Enhanced* entry in System Settings and grant it again.
- With output ON, closing the window keeps the app running in the menu bar.
  Use the menu bar item to reopen the editor, toggle output, or quit. With output
  OFF, closing the window quits. Quit always stops output and releases held keys.
- Unsaved edits are kept as a recovery draft and offered on the next launch.
- Try `examples/radial-media.json` in **Radial Menus** with Output OFF. Select
  a row and choose **Preview Overlay** to see the wheel without sending input.

### Command-line tool

#### Requirements

- A supported macOS version for .NET 11 (Apple silicon or Intel)
- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- An ACK05 connected by USB-C cable (receiver and Bluetooth are unverified)

#### Build and verify

```bash
dotnet build src/Ack05Enhanced.MacCli -c Release
dotnet build tests/Ack05Enhanced.SelfTest -c Release
dotnet run --project tests/Ack05Enhanced.SelfTest -c Release --no-build
alias ack05="$PWD/src/Ack05Enhanced.MacCli/bin/Release/net11.0/ack05"
ack05 doctor
```

`doctor` creates every synthetic event type without posting it. If .NET is
installed outside `/usr/local/share/dotnet`, set `DOTNET_ROOT` to that folder
before running `ack05` directly.

#### Permissions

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

#### Run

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
