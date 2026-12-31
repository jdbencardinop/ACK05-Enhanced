# Roadmap

This roadmap separates preview-release work from later product expansion. `TODO.md`
remains the detailed implementation checklist; this file records sequencing and
scope boundaries.

## Independent v2 development

1. Complete: .NET 11 and portable v5 JSON profiles in both native editors.
2. Tap & Hold, Combos and Radial Menus are editable on macOS. The native radial
   overlay and Output OFF preview are implemented; live hardware validation remains.
3. Bluetooth LE: Core decodes synthetic GATT notifications offline. The
   [Windows Probe](INSTALL.md) (`ble-watch --subscribe`) and
   [macOS app](ARCHITECTURE.md) (`--ble-observe`) have opt-in diagnostics,
   not live BLE output. Both change notification settings and require separate
   authorization. Neither sends vendor commands. Keep Output OFF.

   One [Windows BLE trial](TEST_PLAN.md#windows-ble-observation) delivered
   eight `0003` notifications but no decoded input during a session that
   included button and dial tests. This does not establish that vendor mode
   is required. macOS hardware remains untested. Do not assume USB vendor HID
   is available over BLE. For each OS and hardware revision, verify that service
   `FFE0` is visible and that the diagnostic subscribes to `0002` before
   `0003`. A successful subscription does not prove input works. Record
   whether `0003` reports K1–K10 and Roller Press down/up transitions and
   pulses in both dial directions. Check reconnect behavior with a key held.
   Review these results before considering vendor mode or live output.
   No automatic driver, pairing or firmware changes. Verify the USB cable,
   receiver and Bluetooth independently before advertising support.
4. After stabilization, publish self-contained builds with checksums, a
   runtime patch/rebuild policy, signing and macOS notarization.

## Preview release

The first distributable preview proves the current ACK05 editor and runtime without
expanding the device or action model.

- Choose a release version for `jdbencardinop/ACK05-Enhanced`, retaining
  upstream history and MIT attribution.
- Review the shareable example profile and remove private process names or paths.
- Re-run the Windows workflow for the eventual release commit. The initial
  public main push passed its clean build and 40/40 self-tests on 2026-07-21.
- Verify the current UI at 125% and 150% DPI and on a clean Windows account.
  The 200% maximized/compact-selector path passed on 2026-07-21.
- Exercise corrupt-draft and externally changed-config recovery paths.
- Recheck Output OFF/ON waiting, connected, error, and panic-release states.
- Produce the package, screenshots, hashes, release notes, and an accurate unsigned
  build notice.
- After the preview is public and its installation path is stable, publish a
  Japanese note article covering the motivation, safety boundaries, current
  capabilities, limitations, and public repository link.

The bundled USB receiver and device-attributable direct Bluetooth input remain
documented hardware/transport limitations, not implicit preview-release promises.

## Usability follow-up

- Layer names, duplicate layer, and layer/binding copy-paste.
- Default per-user configuration and startup load/save.
- Recent/Favorites in the Action Library.
- Clearer invalid-drop feedback for pulse-only roller targets.
- Combo timing diagnostics and strict-term warnings.
- Optional auto-start.

## Advanced bindings

- Double Tap and Tap + Hold slots after the current Tap & Hold contract is stable.
- `TO`, `OSL`, `LT`, `LM`, and true multi-tap `TT` behavior.
- Macro editing and additional safe logical actions.
- Import/export and profile sharing with explicit compatibility results.

## Long-term exploration

- Radial action menus with independently assigned activation/forward/backward inputs.
- A native portable device/keymap package.
- A second real-device adapter to validate the generic input boundary before Core
  contracts are generalized.
- MIDI/HTTP/OBS integrations only after an allowlist and release-safety model exists.

See `docs/design/RADIAL_ACTION_MENU_CONCEPT.md` for the concept-stage radial-menu
details. Long-term exploration is not part of the current implementation contract.
