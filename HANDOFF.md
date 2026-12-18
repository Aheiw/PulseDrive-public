# PulseDrive Handoff

Updated: 2026-12-18

- Public repository: `Aheiw/PulseDrive-public`; feature branch: `feature/f87-wired-single-key`; base `main`: `702aa15ea5f84fd13d4594290b789872ea4fb8b4`.
- Purpose: Windows control software for the ATK Dragonfly R1 SE long-battery mouse and AULA F87 Pro keyboard.
- F87 keyboard assignment remains mostly a local draft. This branch adds an experimental wired KEY-layer SET_REPORT candidate: it builds one complete 520-byte report from a pinned community factory-base template and merges every encodable ordinary key value from the current KEY draft. Unexpressed values come from the factory template, so existing custom mappings may be overwritten.
- The `.bin` saved by this path is the outgoing candidate report, not a device backup. The candidate has no device ACK, GET-based backup, readback, or rollback. FN1, wireless, macros, mouse/media outputs, FN2/Tap, and firmware are not enabled by this path.
- Local `cmd.exe /d /c build.cmd` passed 7,319 assertions, including the pinned template SHA-256, multi-key draft report bytes, key usage encoding, and unsupported-value gates. These are offline/fake-transport tests only.
- Hardware status: current PnP check found no `258A:010C` F87 wired keyboard. No F87 HID write or response was observed; real-device application is unverified.
- Cloud status: `Windows checks` run `50280552836` is green for `83d960746da9f32e8ee81c0fc43f92263e7537bf` and uploaded artifact `PulseDrive-Windows-83d960746da9f32e8ee81c0fc43f92263e7537bf` (293,257 bytes). This worktree has newer unpushed multi-key draft changes; run same-SHA CI after the next commit. CI checks compilation and offline assertions only.
- Next: push and run same-SHA CI for the multi-key draft candidate; hardware validation still requires the target F87 Pro wired device.
