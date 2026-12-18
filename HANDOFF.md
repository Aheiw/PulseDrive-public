# PulseDrive Handoff

Updated: 2026-12-18

- Purpose: Windows control software for the ATK Dragonfly R1 SE long-battery mouse and AULA F87 Pro keyboard.
- Current code includes the WPF device panel, offline F87 key/color drafts, macro tools, read-only catalogs, and guarded HID read candidates. These host-side tools are not proof of complete official driver compatibility.
- Local verification: `cmd.exe /d /c build.cmd` passed with 6,768 assertions on 2026-12-18.
- Hardware status: target-device HID responses and keyboard write behavior remain unverified. The wired snapshot command is a community protocol candidate; do not send configuration writes without stronger evidence.
- Next: verify the `Windows checks` run on public `main`, download its `PulseDrive-Windows-<commit>` artifact, then continue keyboard protocol coverage with read-only evidence first.
- CI builds and tests on Windows; it does not provide physical-device validation. Artifact retention is 14 days.
