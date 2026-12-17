# ATK R1 SE 官方能力目录

PulseDrive 的“官方能力目录”是一个只读审计视图，将 ATK HUB 官方脚本中出现的能力、当前主机侧实现和目标设备验证边界放在同一处。它不是设备状态面板，也不会因为某项能力出现在目录里就发送新的 HID 命令。

目录当前包含：

- 型号、固件、配置档索引和电量读取；
- 回报率、DPI 档位和按键防抖；
- 七个宏槽的原始动作只读候选与证据快照；
- 按键映射、灯效、性能、休眠和 RF 参数的待协议边界；
- 配对、配置档切换、恢复默认和固件升级的高风险门槛。

其中“候选读取待真机”“候选读写待真机”和“只读候选待真机”只表示离线编解码器、端点限制和失败路径已经有实现，不表示当前目标鼠标已经成功回包。官方 WebHID 页面筛选的 `FF04:0002` 也不自动等同于 Windows 上的 `FF02:0002` 普通 HID I/O 端点。

窗口支持按关键词、分组和当前状态筛选，并显示命中数量；清除筛选只恢复目录视图，不会改变设备状态或开放新的 HID 操作。

实现位置：

- `src/PulseDrive.Core/Devices/Atk/DragonflyR1SeOfficialFeatureCatalog.cs`
- `app/PulseDrive.App/AtkOfficialFeatureCatalogWindow.cs`

目录条目的原始协议证据见 [ATK 官方脚本静态证据](atk-official-static-evidence.md)；设备验证结论见 [协议证据](protocol-evidence.md)。
