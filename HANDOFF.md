# PulseDrive Handoff

Updated: 2026-12-18

- Public repository: `Aheiw/PulseDrive-public`, branch `main`.
- Last verified public base before the current change: `84c8e9ad1fa2c383ff26b70de393a54eec9ab410`; Windows checks run `50262903934` passed and uploaded artifact `PulseDrive-Windows-84c8e9ad1fa2c383ff26b70de393a54eec9ab410` (284,503 bytes).
- Purpose: Windows control software for the ATK Dragonfly R1 SE long-battery mouse and AULA F87 Pro keyboard.
- The current keyboard change auto-saves and restores the private F87 KEY/FN1 assignment draft at `%LOCALAPPDATA%\PulseDrive\keyboard\current.pdassign`. Import, reset, apply, and export update the local copy; corrupt recovery data is not overwritten silently, and close warns about unapplied or unsaved edits. This remains an offline draft and does not write to the keyboard.
- Local `build.cmd` passed 6,778 assertions, including draft-store recovery and corrupt-file rejection. Cloud validation for the current change is pending until it is pushed.
- Build and test: `cmd.exe /d /c build.cmd`. CI validates Windows compilation and offline tests only.
- Incomplete: device-side F87 key mapping, FN2/Tap, macro binding, and real-device validation. The macro selector only stores a local draft reference; it does not bind or write to the keyboard. Target-device HID responses and keyboard writes remain unverified.
- Next: verify the same-SHA GitHub Actions run for this draft-persistence change, then continue protocol-backed F87 coverage without unverified device writes.
