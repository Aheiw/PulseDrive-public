# ATK 命令证据目录

`DragonflyR1SeCommandEvidenceCatalog` 是 PulseDrive 的只读审计目录，集中记录官方 ATK HUB 静态代码、旧版 Compx 资料和社区候选中出现的命令边界。它不是设备能力探测器，也不会因为命令出现在目录中就发送 HID。

当前目录明确区分：

- `0x06` 七个宏槽的官方 getter：只读候选已实现，仍待目标设备回包；
- `0x07` 宏 setter：官方路径存在，但目标格式、绑定和恢复流程未知，保持高风险禁用；
- `0x0E` / `0x12`：官方确认的当前档案索引和固件只读命令，保留原始响应状态；
- `0x0F`：官方枚举中的档案切换命令，索引、请求字段和恢复语义未确认；
- `0x04`：旧版 Compx 电量查询候选，目标设备仍待真机；
- `0xA6`：另一套 64 字节 Holtek DPI 协议，不能套用到 R1 SE 的 17 字节 Compx 通道。

实现和离线夹具测试：

- `src/PulseDrive.Core/Devices/Atk/DragonflyR1SeCommandEvidenceCatalog.cs`
- `tests/PulseDrive.Core.Tests/AtkCommandEvidenceCatalogTests.cs`

命令目录只提供元数据；所有设备写入仍须独立的目标型号、连接方式、可读基线、响应、回读和恢复证据。
