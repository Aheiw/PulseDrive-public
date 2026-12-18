# PulseDrive Handoff

Updated: 2026-12-18

- Public repository: `Aheiw/PulseDrive-public`; feature branch: `feature/f87-wired-single-key`; verified tip: `7f42d0f173f037a0776447fb9005caebedfa1570`; base `main`: `702aa15ea5f84fd13d4594290b789872ea4fb8b4`.
- Purpose: Windows control software for the ATK Dragonfly R1 SE long-battery mouse and AULA F87 Pro keyboard.
- F87 keyboard assignment remains mostly a local draft. This branch adds an experimental wired KEY-layer SET_REPORT candidate: it builds one complete 520-byte report from a pinned community factory-base template and merges every encodable ordinary key value from the current KEY draft. After a successful Windows HID call, a descriptor-scoped local mirror preserves the latest outgoing report for the next edit; a missing or malformed mirror falls back to the factory template. The mirror is not a device backup, so existing device mappings remain unverified.
- The `.bin` saved by this path is the outgoing candidate report, not a device backup. The candidate has no device ACK, GET-based backup, readback, or rollback. FN1, wireless, macros, chords beyond the observed modifier/two-key subset, FN2/Tap, and firmware are not enabled by this path; observed ordinary keyboard, mouse-button, and media values are encoded offline.
- Cloud Windows checks passed 7,347 assertions, including the pinned template SHA-256, multi-key draft report bytes, standard punctuation/keypad and extended HID usage encoding, observed mouse/media encoding, supported modifier/two-key chord encoding, local-mirror accumulation and malformed-mirror fallback, and unsupported-value gates. These are offline/fake-transport tests only.
- Hardware status: current PnP check found no `258A:010C` F87 wired keyboard. No F87 HID write or response was observed; real-device application is unverified.
- Cloud status: `Windows checks` run `50300905701` is green for `7f42d0f173f037a0776447fb9005caebedfa1570` and uploaded artifact `PulseDrive-Windows-7f42d0f173f037a0776447fb9005caebedfa1570` (298,166 bytes). CI checks compilation and offline assertions only.
- Next: hardware validation still requires the target F87 Pro wired device; do not treat the green CI run as device ACK or key-effect proof.
