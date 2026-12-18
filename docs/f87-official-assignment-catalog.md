# F87 Pro 官方键位指派目录

PulseDrive 提供一个只读的“官方键位指派目录”窗口，集中展示官方 UI 文案确认的指派类别，以及官方包 `skins\fun55x55` 清单中的鼠标、多媒体和高级动作素材文件名。

## 目录范围

- 指派类别：键盘键、鼠标按键、多媒体、组合键、宏、无功能。
- 鼠标素材：`ms_backward`、`ms_forward`、`ms_left`、`ms_mid`、`ms_right`。
- 多媒体素材：`media_play`、`media_bridn`、`media_volinc`、`media_cal`、`media_email`、`media_home`、`media_favor`、`media_mute`、`media_next`、`media_prev`、`media_stop`、`media_computer`、`media_voldec`、`media_briup`。
- 高级素材：`adv_undo`、`adv_disable`、`adv_zoomin`、`adv_zoomout`、`adv_lock`、`adv_run`、`adv_desktop`、`adv_task`、`adv_closewindow`、`adv_reset`、`adv_sleep`、`adv_wakeup`、`adv_lockall`、`adv_aswd`、`adv_lockwin`、`adv_save`。
- 宏编辑素材：`macico`、`mac_keyup`、`mac_keydn`、`time`、`action1`、`action2`。
- 录制控件：`record_nr`、`record_ov`、`stop_nr`、`stop_ov`。

目录共 51 项，包括 6 个官方指派类别和 45 个素材文件名。

目录保留官方资源文件名（包括 `media_bridn` 这类原始拼写），不把文件名翻译或推断成设备命令。窗口不会执行映射、采集输入、模拟系统动作或发送 HID。

窗口支持按关键词和分组筛选，并显示当前命中数量；这只是目录检索，不会把素材转换成可执行的设备映射。

## 证据边界

类别文案来自官方 `Text\sc\text.xml`；素材路径来自官方包的 `skins\fun55x55` 文件清单。静态 UI 文案和图片文件只能证明官方资源存在，不能证明目标 F87 Pro 的设备报文、按键值、宏绑定、动作参数或连接模式兼容性。当前另有有线 KEY 层安全事务候选，可编码已观察普通键、鼠标/多媒体值、受限组合键和内置功能值；未知高级动作、宏绑定、FN1、无线与其他映射仍保持“待协议”，整层候选报文也待真机确认。

键位编辑器另外接受标准 HID Keyboard/Keypad usage `0x74`–`0x7E`（Execute、Help、Menu、Select、Stop、Again、Undo、Cut、Copy、Paste、Find），并可重新指派解码出的 `LCtrl`、`LShift`、`LAlt` 名称。这些是通用 HID 候选编码；官方资源没有确认 F87 Pro 固件支持这些用法或其写入协议，仍需目标设备读回与按键效果验证。
