# ACK05 Enhanced user guide

## Editing model

The editor has two states:

- **Working draft**: every valid edit is applied to the open editor and, while
  Output is ON, hot-swapped into the runtime immediately.
- **Saved configuration**: JSON written only when you choose Save.

Undo and Redo remain available after Save. `Revert to Saved` restores the last
explicit Save and is itself undoable. Closing the tool clears session history.
Dirty drafts are also written separately under Local App Data after a short delay.
After an interrupted or unsaved session, startup offers Restore or Discard. Restore
keeps the explicit-Save baseline for Revert but does not restore Undo/Redo history
or turn Output ON.

## Assign a normal key

1. Open **Keymap** and select a profile and layer.
2. Select K1-K10 or a roller direction on the device map.
3. Choose an action once in the Action Palette.
4. Adjust only the parameters shown in the right inspector.
5. Choose Save when the draft should become the persistent baseline.

Keyboard actions can combine modifiers and a normal key. The Action Palette can
also be dragged onto K1-K10. Pulse-only roller directions reject actions that
require a later key-up, such as MO and Tap & Hold.

## Open an app, file, folder, or URL

1. Select the key, Tap slot, or Combo output to edit.
2. Choose **Open Target** in Common or Targets.
3. Paste an absolute Windows or macOS path or an HTTP/HTTPS URL. Browse selects
   a local file or folder. If the path only works on one OS, set it as an
   override for that OS rather than a Shared binding.
4. Choose **Use target**. The draft updates immediately; choose Save to persist it.
5. Turn **Output ON** when you want physical ACK05 presses to open targets.

Windows handles the target as if it were double-clicked: a folder opens in
Explorer, a URL in the default browser, an associated document in its registered
application, and an executable starts normally. If you know the final item inside
a folder, select that item directly to replace “open folder, then click” with one
button. Launch failure appears in the status bar without turning output off.

Open Target does not interpret command strings, elevate privileges, wait for or
close a program, or store command-line arguments in v1. A configuration received
from someone else may contain launchable targets, so review it before Output ON.

## Keyboard operation

Tab and Shift+Tab move through the workspaces, physical K1-K10 keys, inspector,
and enabled Action Palette cards. Owner-drawn controls use a dotted monochrome
focus cue. When the roller has focus, Left and Right Arrow select CCW and CW for
editing. Unavailable action cards are omitted from keyboard traversal.

## Layers

- `MO(n)` activates Layer n only while its owner key is held.
- `TG(n)` toggles Layer n on each key-down.
- `Transparent` falls through to the highest lower active layer with a binding.
- Tap Toggle / Hold Layer keeps the legacy short-tap toggle and held momentary
  behavior.

Layers are created before layer actions are assigned. Profiles contain 2-8
layers. Removing the last layer is blocked while another action references it.

## Tap & Hold

Open **Tap & Hold**, create a reusable definition, then configure:

- an independent Tap action;
- an independent Hold action;
- the tapping term;
- how another key interrupts the pending decision.

On macOS, click **New**, switch between **Tap** and **Hold**, and choose actions
from the library. Select K1–K10 or the roller press on the map, choose the
layer and scope, then click **Assign**. Rotation has no release event and
cannot use Tap & Hold. The scope applies to the assignment only: editing a
definition updates every key that uses it on either platform. Replace all
references, including platform overrides, before deleting a definition.

In `examples/tap-hold-media.json`, tap K7 to play or pause. Hold K7 for
250 ms to switch the dial from volume to track selection; release K7 to
return to volume. Double Tap and Tap + Hold are not yet implemented.

## Combos

Open **Combos** and create a definition. Pick two different controls on the
map (K1–K10 or roller press, not rotation), choose the active layers and
timing, then select an output from the Action Palette. Combos are shared
between Windows and macOS; they don't replace the individual key bindings.

On macOS, the top layer selector previews shared bindings and sets the layer
for **New**. Use **Active Layers** to change where an existing combo works.
Click the first member again to cancel a pending pick. With keyboard focus on
the map, use the arrows to move and Space to pick each member. Controls used by
a Radial Menu are reserved across all layers. Layer 0 is always active, so
choose a higher layer for a momentary or toggle output.

In `examples/combo-media.json`, K6 and K7 select the previous and next tracks.
Press them within 80 ms of each other and hold both for 250 ms to play or pause.

Combo candidates are evaluated before their individual bindings. If the pair
does not match its timing/order/trigger conditions, buffered member events are
replayed through the normal Tap & Hold and keymap path. Three-key Combos are
deliberately unsupported.

On Windows, Keymap shows current-layer Combo badges by default. Use the compact `Combos <count>`
button above the map to hide them; it changes to `Combos OFF`. This is only a view
preference for the current app session. Combo definitions and recognition remain
active, and Save/Undo are not affected.

## Radial Menus

Open **Radial Menus** and create a definition. Choose one held activation input,
one forward input, and one backward input; the common ACK05 setup is a key plus
Roller CW/CCW. Adjust the hold threshold, pulses per step, pointer/monitor-center
placement, and 4/6/8 clockwise segments. Select each segment, edit its external
label, and choose a safe output from the shared Action Palette.

On macOS, choose **New** and select a numbered segment to change its output.
Use **Edit Label** for its name (1–32 characters). Reducing the segment count
removes trailing entries; **Undo** restores them. Menus apply across layers and
platforms. Combo members cannot serve as menu inputs, and activation also
excludes other activations and Tap & Hold bindings in any scope. To reverse the
dial, choose **Roller CCW** for **Forward**; the two directions swap together.

In `examples/radial-media.json`, the dial adjusts volume and a short K7 press
plays or pauses. Hold K7 for 250 ms to navigate instead. The first clockwise
step selects Play or pause; the first counterclockwise step selects Previous
track. Selecting a row in the editor never performs its action.

Choose **Preview Overlay** to check the wheel without executing actions. On
macOS, keep Output OFF and select a row first. The preview highlights that
row for four seconds. Escape or changing the selection dismisses it. Both
placement modes use the display containing the pointer. The wheel ignores
clicks: they go to the app underneath.

At runtime, hold the activation input until the wheel opens. The first
segment is at twelve o'clock. Navigate, then release activation to run the
highlighted action once. Releasing without a selection cancels. To cancel
after selecting, keep holding activation and press **Escape** on Windows or
in the Mac editor. If another app has focus on macOS, use **Cancel Radial
Menu** in the ACK05 menu bar item instead. Wait for the wheel to close before
releasing. Switching Output OFF, disconnecting, changing the active profile or
configuration, or quitting also cancels. Closing the Mac editor window while
output is active does not quit the app or cancel the menu.

Radial segments currently support Disabled, Keyboard Chord, Mouse Wheel, Open
Target, and TG(n). Held layer output, Tap & Hold, Combo output, nested radial
menus, scripts, and arbitrary command strings are intentionally unavailable.

## ACK05 output

The editor is always available, but ACK05 capture and synthetic output are a
separate safety boundary. The header starts at `Output OFF`; click it to enable
output only when ready. Before enabling it:

1. Keep a normal keyboard and mouse available.
2. Use a harmless test target such as an empty text editor.
3. Review the raw-mode and `SendInput` confirmation.

While active the same button reads `Output ON`. Click it immediately if a mapping
behaves unexpectedly. Turning output OFF, disconnect, configuration replacement,
and normal shutdown release synthetic held keys. Waiting for the device and
connection state are reported in the bottom status bar.

## Keep the remote running in the system tray

Choose **Minimize** to hide the editor from the taskbar without changing output.
Look for the remote icon in the Windows notification area, under **Show hidden
icons** if necessary. Hover over it to check whether output is off, waiting for
the remote, connected, or in an error state.

Double-click the icon to restore the editor, or right-click for **Open editor**,
**Turn output on** / **Turn output off**, and **Quit**. The first request to enable
output opens the editor for confirmation. **Quit** and the window's **X** both
stop output, release held keys, and exit. The next launch starts with output off.

## Profiles and files

Profiles can match the foreground process name; an unmatched process uses the
default profile. Schema v1-v4 files load without translating literal chords or
changing legacy Tap-Hold behavior. **Save writes v5**. Use **Save As** if the
old editor still needs the original.

1. Open [portable-controls.json](examples/portable-controls.json). Start in
   **Shared**. Pick K5 and choose **Copy** from Common. Both computers share
   the binding: Ctrl+C on Windows, Command+C on macOS.
2. Pick **Windows** or **macOS** in the selector beside the layer controls.
   The inspector shows whether the key inherits its action. Assign another
   action to override just this key on this layer. **Use shared** removes
   that override. **Disabled** instead silences this key on the selected OS.
3. In Profiles, set the foreground process name for the selected scope and
   apply the profile. Clear the platform field to inherit the shared name.
   The profile ID, display name and layer structure are always shared.
4. Save one file and sync it yourself. Changing the editor selector does not
   switch the running OS. Output always uses the local computer's bindings.

To send literal Ctrl+C on both computers, choose the individual keys rather
than **Copy**. See [the JSON examples](CONFIG_FORMAT.md#portable-bindings-v5).

Personal `ack05-config.json` files at the repository root are ignored by Git.
Place deliberate shareable examples under `examples/` after removing private
process names or other local details.
