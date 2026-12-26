# Official AULA F87 Pro Visual Assets

Source: the AULA F87 PRO desktop driver. The assets in the source inventory
below were copied byte-for-byte from the listed
paths. The driver was not launched, no device was accessed, and no protocol or
firmware data was inspected.

This branch includes only the 41 PNGs referenced by `../Resources.rsp`.
All third-party artwork remains the property of its respective rights holders.

The selected files are limited to the target F87 PRO keyboard visual, shell
background, navigation states, ordinary control skins, message-frame source,
audio meter, color wheel, record and stop states, upload/user icons, and the
configuration-management action icons. The large welcome image,
progress-dialog backgrounds and unrelated device skins are intentionally
excluded. Navigation numbering is preserved rather than assigning pages from
image names or text-resource order.

All sizes are source pixel dimensions. SHA-256 is calculated over each copied
PNG file.

PulseDrive uses the `main_nr.png` shell only through brand-free crops: the
header starts at source x=66, and both workspace crops start at source y=69.
The source AULA logo is not displayed as the application brand. The keyboard
view uses the original 618 x 237 aspect ratio. `navi2` (key assignments),
`navi3` (lighting) and `navi5` (music) are currently used by the main UI as
their native 50 x 50 normal/down state pairs. Static analysis also links
`navi1/6/7` to page
classes, but that alone does not establish target-model visibility or final
Chinese labels. `navi4/8/9` remain unresolved. Other navigation images remain
source evidence, not guessed page routes.

The AULA branch of `DriverTheme` uses the ordinary `button_nr`, `check`,
`radio`, `combo`, `slider`/`bar` and `sw` source skins. Call sites select the
three combo variants explicitly with `UseAulaComboSkin(0/2/3)`, corresponding
to `combo_nr`, `combo2_nr` and `combo3_nr`. The `button01` and `slider2`
files are embedded source material, not currently applied control skins. The
F87 board-profile import, export, copy, rename and delete actions use their
matching 18 x 18 normal and hover icon pairs; keyboard focus also selects the
hover icon while retaining the text labels and button commands. Importing
these assets does not establish pixel-complete page layouts.
The AULA message frame directly uses `msg_nr` through nine source slices,
preserving its 3 px edges while allowing the center to grow for long text.
Its base is 530 x 200 px. Message actions use the existing `button_nr` skin
at a minimum 120 x 26 px, with the configured text-state colors rather than
local solid-blue/gray overrides. Default cancellation, scrollable text and
keyboard focus paths are retained. AULA windows use square frames. Context
menus use the confirmed `Cfg.ini` menu colors and square corners without
shadow or ATK entry animation. These adaptations do not establish exact
inner-page coordinates or the official message and menu structure.
Unknown AULA animation timings are not inferred from state images or from
the ATK transitions; the shared animation gate excludes AULA scopes.

| File | Source path under install root | Size | Bytes | SHA-256 |
| --- | --- | ---: | ---: | --- |
| `keyimg.png` | `Dev\kb\F87PRO\keyimg.png` | 618 x 237 | 200599 | `5d88e80588a140b14d48960b7df06c00c4fb2089423fcc3fbedcc4400e2034b3` |
| `keyimg-wired.png` | `Dev\kb\wired\keyimg.png` | 618 x 237 | 259537 | `511ff411b1598c67768394249faa14c14ee7c539092195103a3711373f2bc018` |
| `audio_bar.png` | `skins\audio_bar.png` | 11 x 231 | 2305 | `7fc2904d8ebf6270d0927a2f087949e31f65ef5d34a2a1fda9cb4b477e764301` |
| `main_nr.png` | `skins\main_nr.png` | 1200 x 720 | 28841 | `d11793fbef0ed675c70109f16fdefca39be54cb323c90ecc956b5d579ac7c8e2` |
| `bar_nr.png` | `skins\bar_nr.png` | 450 x 3 | 177 | `7efda788fe9761722750ad5eb8b7957bc8128e517981ad0e00f4f668dc0915d9` |
| `bar_ov.png` | `skins\bar_ov.png` | 450 x 3 | 179 | `39abbc4504208a3ddfd2242ef3e336f42b869c1b1d6aeb7e8e1cbb7936638470` |
| `button_nr.png` | `skins\button_nr.png` | 120 x 26 | 973 | `1b69aee17e5b1e54530f8958f63fc36efc5704aede580c8ed5369e3164d56f44` |
| `button01_nr.png` | `skins\button01_nr.png` | 134 x 27 | 284 | `a4754b1697572981f62082510c243d2e48326874595066fbefb4469d902572d4` |
| `button01_dn.png` | `skins\button01_dn.png` | 134 x 27 | 296 | `d7e2ea68865a2e64888dffe3ef076249a5c5f82344e3dfa7312685a20bbe6db1` |
| `icon18x18\copy_nr.png` | `skins\icon18x18\copy_nr.png` | 18 x 18 | 3004 | `62235019cc93768e6fe3824f36f1ff8cb52509dbfa95f533638a83a8ffa217f0` |
| `icon18x18\copy_ov.png` | `skins\icon18x18\copy_ov.png` | 18 x 18 | 2999 | `32ba93b200f1761b298fead53c4746a2c11d2115be9d9746763498ac57eeb7c8` |
| `icon18x18\del_nr.png` | `skins\icon18x18\del_nr.png` | 18 x 18 | 3083 | `415e271d0dfa4511ee42e917ee1a08df56b2c8cfa4d954a06dd611ea35e4d6a9` |
| `icon18x18\del_ov.png` | `skins\icon18x18\del_ov.png` | 18 x 18 | 3079 | `282985f6b17440706e8098fb1d86a88132aaddd2ddbb63f78b7be56028a9a418` |
| `icon18x18\export_nr.png` | `skins\icon18x18\export_nr.png` | 18 x 18 | 3014 | `87268064b8dc53a36b52a4f4747c094442e4746582df171b92fbe4bcd5abb26b` |
| `icon18x18\export_ov.png` | `skins\icon18x18\export_ov.png` | 18 x 18 | 3034 | `a6908ac6ca974ef0842cdd88595676a2163d7fd0070e9d643225f573ef10e290` |
| `icon18x18\import_nr.png` | `skins\icon18x18\import_nr.png` | 18 x 18 | 3006 | `a2ddea92ffecce474d3cdab259f27f15d2ef6faf9c9a10743544e4a710515c79` |
| `icon18x18\import_ov.png` | `skins\icon18x18\import_ov.png` | 18 x 18 | 3014 | `feb2017120ca9ba60d198c31ea5a98ffa099a2eb489773af3f1916b9fff3a386` |
| `icon18x18\rename_nr.png` | `skins\icon18x18\rename_nr.png` | 18 x 18 | 2902 | `3c46c296c283516bd5a9ed6c7057ca04b9384bfce5cc62ccc84c2d191a1b5333` |
| `icon18x18\rename_ov.png` | `skins\icon18x18\rename_ov.png` | 18 x 18 | 2878 | `32980085c49826ec1b089abca7a2c85ba40b33fcf1bc75014dcba0c6111be388` |
| `check_nr.png` | `skins\check_nr.png` | 13 x 13 | 185 | `3a289d8672581b7fe5ff119636b9e0da0fa6874c50e1ab3a7b9e1745c5bcd093` |
| `check_dn.png` | `skins\check_dn.png` | 13 x 13 | 344 | `c7c126bd2b7bbefa80dc895db358fbefff2cc62e35f0049f5c4ba6bc3fa74d71` |
| `combo_nr.png` | `skins\combo_nr.png` | 236 x 32 | 3917 | `8f9704c3eb2267ad2e69a50805a1869a05119bc437dbde1ff8dffa5907eccf85` |
| `combo2_nr.png` | `skins\combo2_nr.png` | 196 x 21 | 3743 | `48e3fda5fb33b38949b88e4b963c17a0322c4c9ff6fa47c71bec93a67c354868` |
| `combo3_nr.png` | `skins\combo3_nr.png` | 130 x 21 | 3663 | `6cb9ef83a01590c0f534550a47131fae90d109ea949536b27c69dfd85c6b75dd` |
| `msg_nr.png` | `skins\msg_nr.png` | 530 x 200 | 3534 | `e49f0f3aa3eb32351275c13b454a00a049c707bb6dfcd4fc10515a0f6de6296c` |
| `radio_nr.png` | `skins\radio_nr.png` | 15 x 15 | 361 | `5a0ba1b86962b9d9c992b63671fb545c84b8fb474e1370a35d849aa314f682da` |
| `radio_dn.png` | `skins\radio_dn.png` | 15 x 15 | 543 | `5ad6884fd1b37b64b2b0070c075162ad4e90a5cee59419645adb4a21cf3a5d54` |
| `slider.png` | `skins\slider.png` | 12 x 12 | 272 | `954ff954370e625c71910e8ead13b6d4f172f0c79f986fc40cc76bd6e48a9a6d` |
| `slider2.png` | `skins\slider2.png` | 14 x 7 | 2851 | `506101ee9eeaa6d0a78a9cff6281586d4b59a80fe614d5f3bf52e9e37945dbe7` |
| `sw_nr.png` | `skins\sw_nr.png` | 44 x 17 | 466 | `7fa6ced8fdc4617dc3a7ed7056d59966f6c3149fe99df9c9cf0610c4ff8eb5dd` |
| `sw_dn.png` | `skins\sw_dn.png` | 44 x 17 | 476 | `633c04f356f83f76e3ff21169bcca598a3e16d333410287f84c42184c8ec2ae4` |
| `navi50x50\navi1_nr.png` | `skins\navi50x50\navi1_nr.png` | 50 x 50 | 3424 | `ac5d8c0c6290fa78d604e10fddb327c536cbb0da51d6d1a0621d74fc469de331` |
| `navi50x50\navi1_dn.png` | `skins\navi50x50\navi1_dn.png` | 50 x 50 | 3406 | `e31c30e78b94e54e1d5dcd50df10fd600b2a7ee677f434229bb82e47e2a8831e` |
| `navi50x50\navi2_nr.png` | `skins\navi50x50\navi2_nr.png` | 50 x 50 | 3244 | `19e726cb1658881fa3da73f0b4d68b8cbbcd1214e34cfd95eb21f431aabf7fdb` |
| `navi50x50\navi2_dn.png` | `skins\navi50x50\navi2_dn.png` | 50 x 50 | 3255 | `0486d78574eefb9f4033c0abacb0746c19f41b083e22d2824c52220fb0dd1ff8` |
| `navi50x50\navi3_nr.png` | `skins\navi50x50\navi3_nr.png` | 50 x 50 | 3929 | `0dfb7b28c71db54bc06c2247cfbe9631c63c05bd09e67102412623bdc7d91ad1` |
| `navi50x50\navi3_dn.png` | `skins\navi50x50\navi3_dn.png` | 50 x 50 | 3861 | `8a34914f06373e20e717360ad2f763edb67dcc712bc374f2bc84629954d3a753` |
| `navi50x50\navi3_nr2.png` | `skins\navi50x50\navi3_nr2.png` | 50 x 50 | 1496 | `715333170534632d10934ac8bda7a9167b99c5d1e31c69090f18c3e8de4b2593` |
| `navi50x50\navi4_nr.png` | `skins\navi50x50\navi4_nr.png` | 50 x 50 | 3545 | `0d564121c92e268a61d3cefb33392b4b06c21eae76cccf3579da665160a5d8f5` |
| `navi50x50\navi4_dn.png` | `skins\navi50x50\navi4_dn.png` | 50 x 50 | 3503 | `923de9f0ee3d4e3b68e2a6b01e3a50983ef04b1590fff57c81d4747c9eed37ac` |
| `navi50x50\navi5_nr.png` | `skins\navi50x50\navi5_nr.png` | 50 x 50 | 2640 | `99dacedab4589d1a1091ee8a210a9b68db6ea8269a191693221c02320196965e` |
| `navi50x50\navi5_dn.png` | `skins\navi50x50\navi5_dn.png` | 50 x 50 | 2457 | `73b511129cb66ad751e0f54fe8d65344b899846b49aedba86352a921d0f9a09f` |
| `navi50x50\navi6_nr.png` | `skins\navi50x50\navi6_nr.png` | 50 x 50 | 3958 | `64bd678f387af722c2f4e79831251b440c5a6f21644697f2be9897fb59241afb` |
| `navi50x50\navi6_dn.png` | `skins\navi50x50\navi6_dn.png` | 50 x 50 | 3437 | `24bfd0a4f6f176e4edc639d4a26742248ff30897857b1b3d6c36b837d4e7bb96` |
| `navi50x50\navi7_nr.png` | `skins\navi50x50\navi7_nr.png` | 50 x 50 | 3703 | `65b646dff75425039a2fd293721c360874f79251e1535454ea614305551df978` |
| `navi50x50\navi7_dn.png` | `skins\navi50x50\navi7_dn.png` | 50 x 50 | 3649 | `ec8562fbfdef79e92a4731bf73df9e2d6850ec78ba23770e8c4f0da78ea39218` |
| `colorwheel.png` | `skins\colorwheel.png` | 116 x 117 | 17138 | `a78e78d68dce4ce6d1ba1c9c269c764a3082afad4cf2d7f31ac0918b9b9cd874` |
| `record_nr.png` | `skins\record_nr.png` | 10 x 10 | 255 | `cb58150cb8ebadc85e4fe1b1625ca78a514bd0388ba90e3dd1f3fd76affb57de` |
| `record_ov.png` | `skins\record_ov.png` | 10 x 10 | 332 | `6bfcc34869324021046309cf1c79cc58828852bd0ee9b4a036a14c1a85a4eb04` |
| `stop_nr.png` | `skins\stop_nr.png` | 10 x 10 | 165 | `6d726d530913147a0e936d0b605cc86db416f22720681f5348f3d6efef2f75ea` |
| `stop_ov.png` | `skins\stop_ov.png` | 10 x 10 | 178 | `7dc715ffc1befa222ab9b21ee0702895230985171a9b7b5af86e89b1540eba79` |
| `upload.png` | `skins\upload.png` | 20 x 20 | 3532 | `a3760f7c3a9d68b04b2ffa8e0fc111c4197b24de98244f94461ab2ae112ddf43` |
| `user.png` | `skins\user.png` | 20 x 20 | 3513 | `b59eb21419b7f1cefea9361d649f0a692e6c122213b228022baa62d56465e84e` |

Source inventory: 53 PNG files, 618179 bytes. Each copied file was compared byte-for-byte
with its source under the installed driver directory.
