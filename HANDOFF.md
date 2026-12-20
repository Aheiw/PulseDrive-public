# PulseDrive Handoff

Updated: 2026-12-20

PulseDrive integrates the AULA F87 Pro keyboard and ATK / VXE R1 SE+ long battery mouse. Firmware upgrade is outside the requested scope. Existing uncommitted keyboard and mouse work is preserved in this integration worktree.

## Current Offline Result

- Full Release build: 11,077 assertions passed.
- ATK mouse focused suite: 1,493 assertions passed.
- F87 wired keyboard focused suite: verified in full Release build (standalone `--test-f87-wired-keyboard` takes >10s).
- Offline WPF inspection: seven windows measured; 20 lighting modes, 91 palette slots, six mouse editor pages, 66 keyboard mapping cases, and 10 mouse input transitions checked.
- Explicit build manifest: 142 of 142 C# files resolve.
- `git diff --check`: zero issues on all modified `src/`, `app/`, `docs/`, and `tools/` files (pre-existing trailing whitespace remains only in `build.cmd` and `tests/PulseDrive.Core.Tests/Program.cs`).

All of these are source, offline, or fake-transport checks. They do not prove an untested command or setting works on the devices.

## Keyboard

The wired F87 path now has complete offline configuration snapshots covering device macros, KEY, FN1, per-key colors, palette, and LED/settings blocks. Profile application writes only changed blocks, records durable recovery data before writes, verifies readback, rolls back on failure, and leaves an interrupted transaction for explicit recovery.

The UI includes KEY/FN1 assignment, macro library and recorder, macro upload/binding candidate, lighting, palette and per-key color editors, board profile import/export/switch, and recovery paths. Prior hardware evidence remains valid for identity and KEY/FN1/LED reads, ordinary KEY remap and restore, and the listed left/right modifier input events. FN1 writes, device macros, lighting effects, per-key RGB, other settings, wireless behavior, and power-cycle persistence still need target-device acceptance.

Music mode now captures WASAPI loopback audio into `F87OfficialSpectrumProcessor` (exact 23 official frequency centers 30..16000 Hz, Hann-windowed 2048-point FFT, dB conversion, gain scaling, and ring-buffer smoothing, with `OutputMeter` fallback) and renders the 11 official animation algorithms mapped from `OemDrv.exe` and the four official ET layout files (`audiobar.txt`, `flower.txt`, `happy.txt`, `stream_h.txt`) to `F87ProKeyboardLayout.Official.Keys` via command `08`. Actual LED output awaits target-device acceptance.

Wireless color writes (`ApplyKeyboardAllKeysColorAsync` and `ApplyKeyboardPerKeyColorsAsync`) now immediately reject blind writes in Chinese because wireless color readback is unsupported.

## Mouse

The R1 SE+ identity was previously observed on the F58E receiver (`CID 02`, `MID 1F`). The prior full read stopped at `0x0472`. The new RAW2 plan uses 318 response frames and aligns macro reads to the slot header, count, and action block boundaries; offline tests verify it skips `0x0472` and reads `0x0474`. No post-change device read has established that the receiver accepts this plan.

The offline editor covers eight DPI stages with independent X/Y values, six button records, shortcuts, macro slots and bindings, report rate, debounce, sensor/performance and sleep values, indicator settings, and profile management. Complete backup/restore and durable interrupted-transaction recovery are implemented behind the validated wired write gate. Do not treat offline coverage as a real device backup or successful mouse write.

Legacy macro transaction journals now migrate to aligned recovery blocks before rollback output. Tests cover already restored state, attempted prefixes, unrelated edits, and interruption during the migrated rollback followed by recovery in a new service instance. Successful configuration transactions return their complete verified state; the editor retains that state as its next baseline instead of discarding stale-edit protection.

Reverse-engineering of `OemDrv.exe` (`0x0048D859` etc.) and `F87PRO\KB.ini` confirmed that `LED+17` is `ShowAutoDetect` (absent/0 in `F87PRO\KB.ini`) and `LED+16` is independent settings item ID `7` (`profile+0x3334`/`0x3338`), distinct from `ShowDebounce` (`LED+3`) and `ShowSleep` (`LED+0x18`). `F87ProWiredFeatureCodec.IsWritableLedOffset` keeps both `0x16` and `0x17` read-only and preserved rather than opening blind writes.

## Workspace and Next Check

The canonical source workspace is `C:\Users\AheiwNoa\Documents\Codex\PulseDrive` on branch `codex/pulsedrive-complete`. Build output and offline UI captures stay under `artifacts\tests`; device backups remain in the per-user PulseDrive data folder and are not part of source cleanup. Old dirty experimental worktrees and delivery snapshots are retained until their unique source, acceptance evidence, and recovery materials are verified against this workspace. `PDR1RAW2` supports old `PDR1RAW1` files. The report documents the exact backup scope and recovery limits.

The remaining work is to close the known official-algorithm and target-device evidence gaps, then perform one concentrated hardware acceptance for the functions that have complete offline safety paths. Do not upgrade firmware, reset pairing, or restore factory defaults.
