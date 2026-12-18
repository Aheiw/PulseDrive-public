# PulseDrive Handoff

Updated: 2026-12-18

- Public repository: `Aheiw/PulseDrive-public`; feature branch: `feature/f87-wired-single-key`; verified tip: `0792988f84f056c3f862e9f38dedbafff93d7e10`; base `main`: `702aa15ea5f84fd13d4594290b789872ea4fb8b4`.
- Purpose: Windows control software for the ATK Dragonfly R1 SE long-battery mouse and AULA F87 Pro keyboard.
- F87 keyboard assignment remains mostly a local draft. This branch adds an experimental wired KEY-layer SET_REPORT candidate: it builds one complete 520-byte report from a pinned community factory-base template and merges every encodable ordinary key value from the current KEY draft. After a successful Windows HID call, a descriptor-scoped local mirror preserves the latest outgoing report for the next edit; a missing or malformed mirror falls back to the factory template. The mirror is not a device backup, so existing device mappings remain unverified.
- The `.bin` saved by this path is the outgoing candidate report, not a device backup. The candidate has no device ACK, GET-based backup, readback, or rollback. FN1, wireless, macros, mouse/media outputs, FN2/Tap, and firmware are not enabled by this path.
- Local `cmd.exe /d /c build.cmd` passed 7,329 assertions, including the pinned template SHA-256, multi-key draft report bytes, standard punctuation/keypad usage encoding, local-mirror accumulation and malformed-mirror fallback, and unsupported-value gates. These are offline/fake-transport tests only.
- Hardware status: current PnP check found no `258A:010C` F87 wired keyboard. No F87 HID write or response was observed; real-device application is unverified.
- Cloud status: `Windows checks` run `50290607442` is green for `0792988f84f056c3f862e9f38dedbafff93d7e10` and uploaded artifact `PulseDrive-Windows-0792988f84f056c3f862e9f38dedbafff93d7e10` (294,826 bytes). CI checks compilation and offline assertions only.
- Next: hardware validation still requires the target F87 Pro wired device; do not treat the green CI run as device ACK or key-effect proof.
