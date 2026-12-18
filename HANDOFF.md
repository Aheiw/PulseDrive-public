# PulseDrive Handoff

Updated: 2026-12-18

- Public repository: `Aheiw/PulseDrive-public`, branch `main`.
- Verified public commit: `d3ec1514b97e8c10d305f5257b675830c30d20e6`.
- GitHub Actions run `50249212516` passed Windows build, manifest, whitespace, artifact checks, and 6,768 offline assertions. Artifact `PulseDrive-Windows-d3ec1514b97e8c10d305f5257b675830c30d20e6` is available through 2027-01-01.
- Purpose: Windows control software for the ATK Dragonfly R1 SE long-battery mouse and AULA F87 Pro keyboard.
- Current code includes the WPF device panel, offline F87 key/color drafts, macro tools, read-only catalogs, and guarded HID read candidates. These host-side tools are not proof of complete official driver compatibility.
- Local and downloaded cloud test runners both passed `6768 assertions`; build command: `cmd.exe /d /c build.cmd`.
- Incomplete: F87 device-side key mapping, FN2/Tap, macro binding, and real-device validation of the wired snapshot. Target-device HID responses and keyboard writes remain unverified.
- Next: continue F87 protocol coverage using verified evidence; keep unverified commands read-only and do not claim official feature parity.
- CI validates Windows compilation and offline tests only; it does not provide physical-device validation. The build artifact is retained for 14 days.
