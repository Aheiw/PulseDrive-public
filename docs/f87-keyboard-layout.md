# F87 Pro Keyboard Layout Viewer

The offline viewer uses the `KEY` and `FN1` sections from the local AULA F87 Pro driver file:

`D:\备份\F87 PRO\Dev\kb\F87PRO\KB.ini`

The source identifies the F87 Pro, wired `258A:010C`, wireless `3554:FA09`, firmware profile `Fw=24`, and `MatrixLen=128`. The embedded table contains all 87 `KEY` entries and the 37 explicit `FN1` entries from that file. Key labels are the adjacent vendor comments; positions, code bytes, LED indices, and FN1 values are retained as supplied.

The viewer is local-only. Opening it does not enumerate, read, or write HID devices. It shows the bundled default layout, not the keyboard's current state, and does not edit or apply mappings.

FN1 values are kept as raw vendor data. Entries absent from `FN1` are shown as “not listed; behavior unconfirmed”; they are not assumed to inherit the default layer or to be disabled. Packed FN1 targets are not decoded as standard HID usages. LED indices remain sparse and are not renumbered.

The file contains no macro sequence format or macro write protocol. This viewer therefore does not implement device-side key remapping or macros.

The official Chinese UI also exposes `FN2` and `Tap` tabs, but the bundled wireless and wired `KB.ini` files contain no mappings for either layer. The viewer shows those two entries as read-only evidence pages and deliberately does not infer inherited keys, synthesize mappings, or write them to a device.
