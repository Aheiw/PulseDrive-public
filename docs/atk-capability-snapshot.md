# ATK R1 SE 能力诊断快照

`DragonflyR1SeMouseCapabilitySnapshotCodec` 将已经通过 PulseDrive 编解码器验证的只读结果合并为一个本机审计 JSON：

- HID 端点描述符身份；
- CID/MID、未经解释的原始状态字节与型号候选；
- 固件两个原始字节、固件响应原始状态字节、格式化版本、当前配置档索引及其响应原始状态字节；
- 电量、充电标志、观察时间和诊断详情；
- 回报率、DPI 档位数量、当前档位和按键防抖；
- 已验证的主配置块和性能配置块原始十六进制数据。
- Motion Sync、熄灯计时、直线修正和波纹控制的官方字段原始码；
- 主配置和性能块的未经解释的响应状态字节（直接从离线块创建的对象为 `null`）。

格式名为 `PulseDrive.AtkCapabilitySnapshot`，当前 schema 版本为 `1`。它是 PulseDrive 私有证据格式，不是 ATK 官方配置档；没有反序列化、导入、执行、配置档切换或设备写回路径。创建快照要求至少存在一项已验证的观察结果，并拒绝属于其他设备族的电量记录。

该快照只接受现有读取器已经成功解析的对象，不新增 HID 命令，也不把静态官方能力目录当成设备状态。目标设备没有有效回包时，不能伪造或补写字段。`FF02` 与官方 WebHID `FF04` 集合映射的边界仍按 [ATK 官方脚本静态证据](atk-official-static-evidence.md) 执行。

新增字段均可为空，保留 schema 1 及旧字段。原始码不是开关状态或时间单位的证明；读取通过只
表示帧与字段校验通过。公开写入入口已关闭。

实现和离线夹具测试：

- `src/PulseDrive.Core/Devices/Atk/DragonflyR1SeMouseCapabilitySnapshot.cs`
- `tests/PulseDrive.Core.Tests/AtkMouseCapabilitySnapshotTests.cs`
