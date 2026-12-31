# Architecture

## Data flow

```text
ACK05 USB / receiver
        |
Windows or macOS HID transport + documented raw-mode opt-in
        |
raw report decoder + transition tracker
        |
physical Down / Up / Pulse (no reserved key)
        |
profile-aware keymap layer router
  - active layer stack
  - Transparent fall-through
  - MO / TG / Tap-Toggle-Hold
  - down-time layer capture
  - reusable Tap & Hold resolver + interrupt modes
  - exactly-two-key Combo resolver before ordinary binding resolution
  - hold-to-open Radial Menu resolver after Combo detection
  - timer-driven Hold confirmation
        |
logical action engine
        |
OS-neutral synthetic output registry (Core)
        |
Windows output boundary            macOS output boundary
  - SendInput                        - CGEvent keys/modifiers/scroll
  - shell-delegated Open Target      - NSEvent media keys
                                     - /usr/bin/open Open Target
        |                                  |
GUI / Probe CLI                     AppKit editor + ack05 CLI (macOS)
```

The input service can still instantiate the legacy two-layer router for probe
and regression tests. Configured GUI/CLI runs use pass-through physical events
and resolve schema v5 layers, Combo definitions, Tap & Hold definitions, and leaf
actions after the foreground profile is selected.

## Module responsibilities

### `Ack05Enhanced.Core`

Contains no native dependencies. It owns report decoding, physical transition tracking,
reconnect-session reset events, schema v5 configuration and validation, v1-v4 migration,
profile selection, `Ack05KeymapLayerRouter`, logical actions, and the
Output ON runtime.

`Ack05LiveRuntime` and its internal `ConfiguredAck05InputSink` select the profile,
then compose the keymap layer router, action engine, and `Ack05SyntheticOutput`
pressed-key registry. Hosts inject four adapters: `IAck05ReportSourceFactory`,
`IAck05InputInjector`, `IForegroundProcessProvider`, and an optional
`IAck05TargetLauncher` (null disables Open Target and raises a notification).

`IAck05ReportSource.TryDecodeSnapshot` defaults to the HID decoder. The input
service passes successful decodes to `Ack05InputSession.ProcessSnapshot` and
ignores rejected reports without changing held state. A zero-byte read ends
the session. Before source disposal, `OnSessionResetAsync` gives raw observers
non-cancelable reset events. Configured sinks instead reset the keymap directly:
feeding forced releases through normal routing could commit a pending tap or
the selected radial action.

The offline `Ack05BleProtocol` follows the
[ACK05 BLE protocol notes](https://github.com/LiveNL/ack05d/blob/2b5502d993fa7255bad841e2d2a734316353202b/docs/PROTOCOL.md).
On service `FFE0`, only `0003` supplies input. The documented ten-byte `02 F0`
state includes the held mask and optional dial pulse. `02 F8` ends the session;
adapters must discard stale notifications and reconnect, not synthesize an
all-up frame. Ignore `0002` acknowledgements, battery frames and malformed
input for routing. Empty notifications are not zero-byte stream reads.

Configuration/profile/disconnect/shutdown changes run panic release before state
replacement. A held synthetic key therefore receives key-up even if layer or
profile semantics change while it is down.

`Ack05LiveRuntime` also publishes immutable radial overlay state to the host. The
state contains labels, action kinds, placement mode, and selected index only;
hosts do not own the menu-selection state machine.

`Ack05KeymapLayerRouter` owns active momentary/toggled layers for one profile.
It resolves higher numbered active layers first, skips Transparent, captures the
resolved layer/action on key-down, and uses that capture on key-up. Reset emits
matching Up events for ordinary held controls and clears every active layer.
It also owns pending Tap & Hold state. Leaf action overrides are emitted only after
Tap or Hold is resolved; hosts call `Tick()` from a 10 ms timer for timeout-only holds.
Combo detection is the first stage inside the same router. It snapshots the active
layer, buffers candidate member events, suppresses a successful pair, and replays a
failed attempt into Tap & Hold and normal binding resolution using captured times.
The same `Tick()` confirms Press and Hold-together matches without a new HID event.
Radial Menu activation is then buffered before ordinary binding resolution. Its
hold threshold is confirmed by the same host timer; short activation presses are
replayed, while an open menu consumes its three controls and emits one selected
leaf action only when the activation input is released.

### `Ack05Enhanced.Windows`

Owns HID enumeration/opening, the documented ACK05 raw-mode command, reconnecting
report source, foreground process lookup, SendInput mapping, and the shell Open
Target launcher. `WindowsAck05Runtime.Create()` wires them into `Ack05LiveRuntime`.

`WindowsBleReportSource` is an experimental input source for the Windows Probe
only. Its connection interface keeps WinRT out of the cross-platform self-test
build. The Probe uses the Windows SDK projection selected by its target
framework. It requests pairing and connection flags on Bluetooth LE
association endpoints. `WindowsBleDiscovery` selects one paired match by
the requested name rule. Only `--shortcut-remote` selects the generic name.
It pins the first unique match for that watch, requires a connection and
checks the model on the same GATT link before subscribing, including on retry.

The Probe subscribes to acknowledgements before state and never writes the
vendor command channel. It counts acknowledgement callbacks without reading
their payloads. The report source counts state notifications before queuing
valid snapshots. Disconnect, session end and queue overflow invalidate the
entire queue, so received snapshots need not reach the input sink.
`WindowsBleWatch` counts delivered physical transitions separately from
session cleanup and reports totals after disposal. Each reconnect starts
with fresh subscriptions, counts and input state.

### `Ack05Enhanced.MacOS`

Owns the macOS adapters through direct P/Invoke, with no third-party packages:

- `MacHidAck05ReportSource` opens the vendor collection with `IOHIDDevice` on a
  dedicated `CFRunLoop` thread. That thread owns every native resource and
  releases it after unregistering callbacks. Reports enter an unbounded channel
  so a release report is never dropped; device removal completes the channel and
  the shared input service reconnects.
- `CGEventInputInjector` maps keys to Carbon virtual key codes, posts modifiers as
  `flagsChanged` events with consistent left/right flag bits, posts media keys as
  `NSSystemDefined` auxiliary-button events, and posts line scroll events.
- `MacForegroundProcessProvider` reads the owner of the frontmost normal window
  through `CGWindowListCopyWindowInfo` and `proc_pidpath`.
- `OpenCommandTargetLauncher` runs `/usr/bin/open` with an argument list and no
  shell.
- `MacAck05Runtime.Create()` wires them into `Ack05LiveRuntime`.

The macOS app executable accepts `--ble-observe` alone for a single diagnostic
session (up to 30 seconds). This starts a separate CoreBluetooth delegate,
not the editor or live runtime. macOS may request Bluetooth permission. It
requires exactly one already system-connected `FFE0` peripheral with `ACK05`
as a separate word in its name (spaces, hyphens or underscores separate words).
It does not scan, choose a stored address or initiate pairing.
After confirming `0002` notifications it subscribes to `0003`. The observer
uses Core's transition tracker to print physical transitions and pulses, not
profile actions or device identifiers. Session end stops observation; a new
invocation starts fresh. Exit status: 0 for observed state, 1 for no state,
2 for an error.

This is not validated on hardware. Notification subscriptions change GATT
notification settings, but the diagnostic never writes a vendor command to
`0001`. Devices that need a vendor-mode handshake may send no state. Normal
Bluetooth HID shortcuts can still fire independently of this app. Do not use
on hardware without separate authorization.

### `Ack05Enhanced.MacCli`

Builds the `ack05` command. It mirrors the Probe's opt-in model and adds
`permissions` and `doctor` (creates, but never posts, each synthetic event type).

### `Ack05Enhanced.Probe`

Provides read-only enumeration/monitoring by default. Commands that send the
documented raw-mode command or Windows input require explicit flags. Configured
CLI run uses the same schema v5 router/action pipeline as the GUI. GUI target
launch is enabled only inside Output ON. CLI target launch is separately opt-in.

### `Ack05Enhanced.App`

Owns presentation and explicit persistence. It displays 2-8 layer tabs, the
hardware-shaped key map, action editor, target layer, and tap/hold threshold.
Adding a layer creates Transparent bindings. Removing the last layer is blocked
while any action targets it. The UI does not parse HID or call SendInput directly.

The Instrument Workbench shell keeps the physical map visible beside a
selected-key inspector and a shared action dock. Valid card clicks, parameter
changes, and physical-key drops replace the in-memory schema-v5 binding
immediately. Each committed replacement enters a session history before Live is
hot-swapped. Save updates the comparison baseline without clearing Undo/Redo;
Revert to Saved is itself undoable. A debounced application-layer recovery store
persists dirty drafts under Local App Data with their Save baseline, source path,
file fingerprint, and timestamp. Startup recovery never changes Core semantics;
clean state deletes the envelope and session history remains process-local.
Tap & Hold edits reusable dual-role definitions through a three-column list, map,
and inspector workspace. Its dedicated map presents the current layer, exact
assignment targets, and the keys referencing the selected definition. Combos edits
two-key definitions, layer scope, timing/release policy, and output through the
same action dock and a dedicated physical member map. The
Radial Menus workspace edits the three physical inputs, threshold, navigation
step, placement mode, segment count, external labels, and safe leaf outputs. Its
preview uses the same focusless click-through overlay as runtime but does not
route or execute an action. The overlay is positioned from the pointer or active
monitor center and clamps its full bounds to the selected monitor work area.
The
Keymap device control derives current-layer Combo badges directly from the active
profile; badges are presentation-only selectors and never participate in routing.
The Keymap's process-local visibility toggle only controls whether these selector
controls are created; it never changes Combo definitions or resolver eligibility.
Activating one navigates to the existing definition editor. The header and
the form-owned `NotifyIcon` share one `Ack05LiveRuntime`, output toggle,
and first-use confirmation. Minimizing hides the form without stopping
the message loop. Tray Quit calls `Close()` for draft recovery and key release. A
horizontal `SplitContainer` keeps the editor above the scrollable action library;
its upper panel remains stable as the window grows, while the library receives
the extra height and also accepts direct vertical splitter adjustment.
Map and palette controls retain their child controls across ordinary selection
changes. Text, selection, capability, and motion state are invalidated only when
their value actually changes; category/search changes remain the boundary that
rebuilds Action Palette cards.

### `Ack05Enhanced.Mac`

The native macOS keymap editor and menu bar app, written against the .NET macOS
AppKit bindings (`net11.0-macos`). It binds the shared `Ack05EditorDocument`,
editing helpers, action catalog, and label formatting from Core, and drives
Output ON through `MacAck05Runtime`, so it never parses HID or posts events
itself. Layout is frame-based custom drawing that mirrors the Instrument
Workbench: header, profile/layer context bar, hardware-shaped map, inspector,
action palette, and status bar, with light and dark appearances.

- `EditorWindow` owns document commands (open, save, revert, undo/redo), binding
  replacement, profile and layer commands, and the debounced recovery draft.
- `LiveController` owns the single runtime, the first-use confirmation, the
  Input Monitoring and Accessibility requests, and main-thread marshaling of
  runtime events. Configuration changes are applied to a running runtime only
  after validation, as on Windows.
- `AppDelegate` owns the main menu, the menu bar status item, launch recovery,
  and quit. Quit persists the recovery draft and disposes the runtime, which
  releases every held key, before the process exits.
- `--snapshot <png>` renders the editor offscreen for documentation and CI. It
  never starts the runtime, opens the device, or posts events.

Tap & Hold uses the shared action catalog's Tap and Hold restrictions. Editing
replaces a profile's definition list through the editor document; assigning a
definition changes only the selected binding scope. The Combos workspace edits
profile-wide definitions through the same document. The first map pick stays
local until a second member completes the pair. The header layer previews shared
bindings, not platform overrides. Radial Menus are profile-wide: the editor
keeps segment selection local, commits input swaps atomically, and uses
`AvailableRadialActivations` to check all layers and scopes. `LiveController`
shows Core's radial state on the main thread in a nonactivating, click-through
`NSPanel`. The Output OFF preview passes only labels, kinds and selection to
the same view. Its timer is invalidated before output starts. Escape is local
to the editor; the menu bar command cancels through Core without a global hook.
The project requires the .NET 11 macOS workload and is built by path, not
through `Ack05Enhanced.sln`.

### `Ack05Enhanced.SelfTest`

Runs deterministic tests without hardware or a separate test framework. Coverage
includes legacy routing, schema migration, multilayer precedence, Transparent,
MO/TG behavior, Tap & Hold, Combo match/fallback/trigger/reset behavior, captured-
layer key-up, Radial Menu validation/lifecycle/reset behavior, live timer
confirmation, reconfiguration, and panic release. macOS key mapping, modifier
flags, media-key encoding, the raw-mode buffer, and the Open Target launcher are
tested on every OS; native binding creation runs only on macOS.

## Configuration boundary

- Schema v5 accepts 2-8 contiguous layers per profile and has no global reserved
  layer key.
- Schema v1-v4 load into v5. Serialization validates and writes the entire
  document, including overrides for inactive platforms.
- `Ack05ProfileSelector` indexes the host's effective names. The router and
  action engine resolve whole bindings for the host when constructing their
  lookup tables, before handling input. The editor scope never enters the
  live runtime. Portable shortcuts become ordinary chords, using the existing
  reverse-release and reset paths.
- Unknown extension data is preserved where the model retains the corresponding
  object.
- File location and atomic `.bak` persistence remain application concerns.

## Device boundary

Transport identifies `VID 0x28BD / PID 0x0202 / usage page 0xFF0A / usage
0x0001`. Raw-mode writes are restricted to the documented command and remain an
explicit opt-in. Firmware, pairing, drivers, and HidHide are outside the process.

The raw held-state mask contains K1-K10 plus the roller center switch. Core maps
the center switch to `RollerPress` with Down/Up transitions; clockwise and
counter-clockwise values remain stateless pulse controls. Configuration migration
adds a disabled `RollerPress` binding to older profiles without changing schema.

Direct Bluetooth currently exposes standard collections but has not provided the
device-identified physical key-state stream needed by the layer router. The
transport interface remains replaceable without changing layer semantics.

## Output boundary

Core emits logical keyboard, wheel, and Open Target events only. The action engine
reference-counts shared modifiers. `Ack05SyntheticOutput` independently records injected pressed keys
and releases them in reverse order on normal Up, reset, failure, or dispose. This
two-level ownership is intentional safety redundancy. Platform injectors only
translate one key or wheel event at a time.

Core also emits an OS-independent Open Target event containing one validated
target string. The Windows adapter expands environment variables and invokes the
shell `open` verb only for fully qualified Windows paths and HTTP/HTTPS URLs.
It rejects POSIX paths rather than resolving them on the current drive.
The macOS adapter expands `%NAME%` variables the same way,
passes only `http`/`https` URLs or existing absolute POSIX paths to `/usr/bin/open`,
and rejects Windows paths from shared configurations at launch time. Failures become non-fatal runtime notifications and do not
alter connection state or the pressed-key registry. Reset never repeats or closes
an already launched target. Configuration validation checks Open Target syntax
only and never reads the local environment, so a portable file validates the same
way on every OS; each adapter applies its own absolute-path rule after expansion.
