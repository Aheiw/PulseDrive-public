# ATK 命令证据目录

`DragonflyR1SeCommandEvidenceCatalog` 是 PulseDrive 的只读审计目录，集中记录官方 ATK HUB 静态代码、旧版 Compx 资料和社区候选中出现的命令边界。它不是设备能力探测器，也不会因为命令出现在目录中就发送 HID。

当前目录明确区分：

- `0x06` 是官方 `GetWirelessDonglePairResult` 配对结果查询，旧文档错误标成 EEPROM 已更正；本轮不发送；
- `0x07` 宏 setter/设置块写入：官方路径存在；宏格式、绑定仍待协议，逐档 DPI 设置仅作为待真机候选；
- `0x08` 是官方 EEPROM getter，供主配置、性能、逐档 DPI、六条按键记录和七个宏槽读取；FF02 与官网集合映射和目标回包仍待确认；
- `0x0E` / `0x12`：官方确认的当前档案索引和固件只读命令，保留原始响应状态；
- `0x0F`：网页端请求帧有离线候选 codec，`commandStatus=0`、`dataValidLen=1`；旧桌面 2.3.39 证明板载索引 `0..2`、自定义索引 `3`，但其 Report ID `0x0B` 与网页端 `0x08` 不同，不能混用；响应状态语义未确认；
- `0x04`：旧版 Compx 电量查询候选，目标设备仍待真机；
- `0x14` / `0x15`：官方命令枚举中的 4K RGB 模式设置/读取；
- `0x16` / `0x17`：官方命令枚举中的超远距离模式设置/读取；
- `0x18` / `0x19`：官方命令枚举中的接收器灯效模式设置/读取；
- `0xA6`：另一套 64 字节 Holtek DPI 协议，不能套用到 R1 SE 的 17 字节 Compx 候选通道；逐档 DPI 编辑使用独立 EEPROM 候选路径。

上述 `0x14` 至 `0x19` 只来自官方脚本的命令枚举静态证据。它们没有目标 R1 SE 长续航版的报文格式、端点映射、响应校验、可读基线或恢复流程，因此目录状态统一为“待型号协议”，不会因为被列入审计目录而发送。

2026-12-19 已关闭通用参数与逐档 DPI 的公开 `ApplyAsync` 和界面应用按钮。内部候选事务仅供
测试程序集执行离线验证；没有完整的目标接口、回读及恢复证据前不重新开放。

实现和离线夹具测试：

- `src/PulseDrive.Core/Devices/Atk/DragonflyR1SeCommandEvidenceCatalog.cs`
- `tests/PulseDrive.Core.Tests/AtkCommandEvidenceCatalogTests.cs`

命令目录只提供元数据；所有设备写入仍须独立的目标型号、连接方式、可读基线、响应、回读和恢复证据。
