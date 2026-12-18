# PulseDrive Handoff

Updated: 2026-12-18

- Public repository: `Aheiw/PulseDrive-public`, branch `main`.
- Last verified public revision: `99ee4ba742421bdd5b4e745fbd0512a61a30820e`; Windows checks run `50250680776` passed and uploaded artifact `PulseDrive-Windows-99ee4ba742421bdd5b4e745fbd0512a61a30820e` (282,594 bytes, available through 2027-01-01).
- Purpose: Windows control software for the ATK Dragonfly R1 SE long-battery mouse and AULA F87 Pro keyboard.
- The current keyboard change adds selection of valid, uniquely named local `.pdm` macros to offline key-assignment drafts. Local `build.cmd` passed 6,771 assertions; cloud validation for this change is pending.
- Build and test: `cmd.exe /d /c build.cmd`. CI validates Windows compilation and offline tests only.
- Incomplete: device-side F87 key mapping, FN2/Tap, macro binding, and real-device validation. The macro selector only stores a local draft reference; it does not bind or write to the keyboard. Target-device HID responses and keyboard writes remain unverified.
- Next: verify the same-SHA GitHub Actions run for the keyboard change, then continue protocol-backed F87 coverage without unverified device writes.
