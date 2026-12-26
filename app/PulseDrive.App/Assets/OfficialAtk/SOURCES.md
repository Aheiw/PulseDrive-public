# Official ATK Visual Assets

The reference for this reproduction is ATK HUB 3.2.37. Static UI resources were
read from `resources/main/app.asar`; no bundled driver code was executed and no
device communication was performed. This branch includes only the assets used
by `../Resources.rsp`. The source inventory below also identifies intermediate
files that are not distributed with the application. All third-party artwork
remains the property of its respective rights holders.

## Sidebar Icons

The thirteen SVGs in `menu-icons` were extracted from the exact static component
declarations in `static/SvgIcon-DANmlWjT.js`. The extractor reads the declared
20 × 20 SVG root attributes and static node data without executing the ASAR
bundle.

| File | Official icon name | SHA-256 |
| --- | --- | --- |
| `light.svg` | `v3-device-light` | `ac4df8ef460043249f3d475ebf716c1b2f7830385d83114c39fdc57082e87de7` |
| `keyboard-key.svg` | `v3-device-change` | `2169b24da0516a826f871092e5a9588f39f2d3caf01a29967b3c175364b62f7f` |
| `music.svg` | `v3-device-music` | `5725b1ccd15fc6380e278368dfca42940825e64aa73a4bc88d4f9a0a6e7281c5` |
| `key.svg` | `v3-device-change-mouse` | `bed1d316ca73a08df285cfb80ccb3e0b4e5538fde899cfd1d0eedfbb3531d5d6` |
| `macro.svg` | `v3-device-macro` | `8d540f7ec54d2b720cade6b25101f1b6fffff9ce7eaac3a12361e3f7ef89b500` |
| `dpi.svg` | `v3-device-dpi-setting` | `987947ae5ba1c20e96975bea10de8aafcb813d77d64201b1252b74ae29dd6bb9` |
| `performance.svg` | `v3-device-performance-mouse` | `6168bc875aa46ea70f28c79a5e92aa70d247dfe55228dbaa609232e2cca75fc9` |
| `params.svg` | `v3-device-per` | `4326641f0294ed8eca607234e937f52e9db0be8e9cceb2395a38cc607dc7039c` |
| `config.svg` | `v3-common-config` | `46ee263af660a08d3c1863e177a300825e2e982de681fc98adc87a5ce8fb98d9` |
| `other.svg` | `v3-common-settings` | `4307dc11e0ddc6f4bb2fca1b726b26f47b907c42f4bc64824b0cfa0583415aa3` |
| `device-keyboard.svg` | `config-keyboard` | `9374c59c82aa3a8bd8489d8c60b2c2c2271d292da166fbdbaebb6976721c6a06` |
| `device-mouse.svg` | `config-mouse` | `eec413a51a74862adc3de7e91d77a7c6e2a351c88c84dec889237963473122f4` |
| `config-selector.svg` | `config-config` | `c83d61afd43397f5c6ccbed690ea6ea07353fdc4c7b1468beff8eae56123332d` |

All extracted files were parsed as XML and verified to have a `20 × 20`
`viewBox` and matching width and height.

The desktop package resolves its R1 front skin from its R1 image cache/CDN
(`../assets/r1/white.webp` or `black.webp`). The packaged preview images here
are the official ATK HUB R1 images already present in this workspace, converted
to PNG for WPF. Byte-for-byte identity with the user's desktop cache was not
verified. They remain the property of their rights holders.

The desktop package's mouse-key view defines a 390 × 600 mouse image and six
front-button labels at fixed image-relative coordinates. Each label uses an
8 px corner radius, 10 px vertical and 20 px horizontal padding, 14 px/20 px
description text, and 18 px/26 px value text capped at 120 px. Its 32 px
selection-icon area sits 8 px beyond the label edge; the unselected ring is
16 px with a dashed `#FF9042` stroke and the selected ring is 18 px with a
solid `#FF6900` stroke. The official view uses no leader lines or markers on
the mouse surface. Its light palette uses a `#EDEEF3` workspace, opaque white
label surfaces, black selected labels, and soft black shadows.

The macro workspace background is available in the official light and dark
variants. Both PNGs are copied byte-for-byte from the archive.

| File | Official archive entry | Size | SHA-256 |
| --- | --- | ---: | --- |
| `macro-grid-light.png` | `static/grid-background-light-CCt-gr6E.png` | 2,132 B | `94a14693bd84db9a3dcb81f114291ce9b3001338a40b62f9e98695e6a93f1976` |
| `macro-grid-dark.png` | `static/grid-background-BqddsO09.png` | 2,225 B | `af89abc84058811643613dded7b71014101bc536fbe74e695bf88a83df93f706` |

## Macro Editor Artwork

The macro editor's static hint artwork is taken from the same local
`app.asar`. `macro-edit-light.svg` is serialized from the exact static
`v3-common-macro-edit-light` component in `static/SvgIcon-DANmlWjT.js`
(UTF-16 offset 853480), using Acorn 8.18.0 to parse its literal attributes,
`N` node declarations, and `O` static markup. No component or driver code is
evaluated. The source inventory identifies the original packaged SVG as
`macro-edit-light-bundled.svg`; its coordinates differ slightly from the
optimized component actually used by the UI. `edit-tip.svg` preserves the
original packaged bytes.

The 4× PNG renders use `sharp` 0.35.6 / libvips 8.18.8.

| File | Official archive entry | Size | SHA-256 |
| --- | --- | ---: | --- |
| `macro-hints/edit-tip.svg` | `static/edit-tip-CMexuhF2.svg` | 12,310 B | `4a73d4afbfdd5a2374048d0b531351e8ba5a31d20c89027bb1f05ec1a10d74d6` |
| `macro-hints/edit-tip.png` | Rasterized from `edit-tip.svg` at 4× | 128 × 128 | `2131dac2a2e25f20156d52c928234bff21b3b966747797d84046ac33752c3c7f` |
| `macro-hints/macro-edit-light-bundled.svg` | `static/macro-edit-light-BTzNLstO.svg` | 4,427 B | `102549c71a5a6860b660aa59ec84e3b439a0fe1f55993d82dde620480cd5520d` |
| `macro-hints/macro-edit-light.svg` | Static `v3-common-macro-edit-light` component | 4,098 B | `d0e51e9f222e2f5c28373fb7e0555c469c505ae8d9eb63dba753d6cb0bf93c1a` |
| `macro-hints/macro-edit-light.png` | Rasterized from component SVG at 4× | 320 × 348 | `09b1596836e299a9bb78695ad1ae07b530b0463195d8bc19a371727f1aeb35ad` |
| `macro-hints/macro-edit-dark.svg` | Static `v3-common-macro-edit` component (UTF-16 offset 857732) | 3,227 B | `f4e249fb2de70e92bf91865afa07f769c92bc7823fdab8e80f6dce2021789a90` |
| `macro-hints/macro-edit-dark.png` | Rasterized from dark component SVG at 4× | 192 × 260 | `6bf0cdafb44a2be9bdd85c1553fab2ac65f731c76f8f1715995ba759c77ae4af` |

The macro illustration includes SVG `foreignObject` elements using CSS
`backdrop-filter`. Both elements and their original styles remain in the
extracted SVG. The raster renderer omits this browser-only background blur:
removing the two `foreignObject` nodes with an XML DOM and rendering again
produces zero differing RGBA bytes. The PNG therefore does not claim to
reproduce this blur or be pixel-identical to the browser-based official UI.
Shapes, gradients, clips, and SVG filters are rendered from the official
component data without redraw.

Both PNGs were decoded and inspected offline. The edit hint has 5,069
non-transparent pixels at 128 × 128. The macro hint has visible artwork,
transparency, and shadows at 320 × 348; the source SVG retains its
80 × 87 aspect ratio.

## Keyboard Light Effect Icons

The ten 40 × 40 source SVGs for `light-effects` were serialized from the
matching static components in `static/SvgIcon-DANmlWjT.js` without executing
the component code.

| File | Official icon name | UTF-16 offset | SHA-256 |
| --- | --- | ---: | --- |
| `breath.svg` | `v3-light-breath` | 1457952 | `6f316a99468a4f9e1f2872668387e6984e60dd91e97c57228b44e40acec0ccb0` |
| `flowers.svg` | `v3-light-flowers` | 1497919 | `1497d6c395da40dfcddb427f2ee97c1a988960467c15e39e0fed0d522e7cdcb8` |
| `neon.svg` | `v3-light-neon` | 1502333 | `73bc55baef6a33b50518614690cf51c7ca1f18451b3a03d1d7a5a1b18dfaa48e` |
| `normal.svg` | `v3-light-normal` | 1518793 | `4b92f549dc466bf9344e29ea8b3d138afc6844f84e2b227ba40e9c5dcf314cbb` |
| `off.svg` | `v3-light-off` | 1530477 | `2e82fa018348df6054b0739690ee043a37f891f1772bb9d7a83d60ce5075ce9e` |
| `rain.svg` | `v3-light-rain` | 1534613 | `8af6833fdc53f0d10d4cd6b3c501cb159d7d25a049972cb51d011842f8fe2b42` |
| `scan.svg` | `v3-light-scan` | 1547187 | `1a474d44e2c3df01f771b189b5bf52c12b63e8f60233db79f7910587fcdf504d` |
| `snow.svg` | `v3-light-snow` | 1550706 | `ceec30a2dccba63695eaa594255266a6a8099cbe6f8bbe016423efb15a0193ed` |
| `wave.svg` | `v3-light-wave` | 1556318 | `16b0f981fca8684584d849c108b95011f2dee0ca8b71b36786901d6beae59a5d` |
| `wind.svg` | `v3-light-wind` | 1557621 | `db50e4019fca571ffeb952ff8cb359ceb7174a0b52955b61d28690beed8aa0ea` |

Each source SVG is rasterized to a 160 × 160 transparent PNG at 4× using
`sharp` 0.35.6 / libvips 8.18.8. Alpha coverage
is checked before writing; the app uses the PNG as an opacity mask so theme and
selection colors remain dynamic.

| File | Size | SHA-256 |
| --- | ---: | --- |
| `breath.png` | 1,187 B | `8fbf89065d85c25db0e52f7ed0b68308533f497730ebbfcbce9892b215965c10` |
| `flowers.png` | 1,313 B | `af987e3bd14a190c17c93d39c17ed5d10ca1b9ececae847274fbe5240eccf3d4` |
| `neon.png` | 2,134 B | `09e3ffa121f8aa81f16c37456c8acb59ed7d5a6fc88526472c7f22f1fffe0f95` |
| `normal.png` | 3,819 B | `482e0277b3b7ddc848606315ada59c0b82baef2e95277a4c8213bbbe56a1fd7f` |
| `off.png` | 987 B | `c79e88a9cd4af97182720994897aeb2d2fa3629e985d23162504fedf329dab40` |
| `rain.png` | 5,745 B | `9e93464b5b7ce3765584360367daffac9b70fe477da265e4246950982a505d8d` |
| `scan.png` | 9,132 B | `65ba60b5635ea590414157f289ad666d1d61f476eeeac50b3623c63594b6506d` |
| `snow.png` | 1,243 B | `7c680a12e90014bc2f230eb1ee51d4c1675fa06f258c9e61743e92863eac7c6f` |
| `wave.png` | 6,128 B | `f66a912891dc764e353c8262f472d76e602f225b88a9f7fdc1db8857bc868953` |
| `wind.png` | 1,315 B | `f44308ce078980dbc09dc00aae4fb6aeebc049bd3719071ae984d7efbde27b00` |

PulseDrive maps F87 effect names to these visuals only where the wording has a
clear counterpart in the official icon catalog. This is a presentation choice,
not a claim that F87 effect IDs, algorithms, or capabilities match ATK; all
unmapped effects retain the generic official lighting icon.
