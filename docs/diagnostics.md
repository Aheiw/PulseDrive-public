# 诊断与证据导出

主界面的“诊断与证据”窗口用于把当前扫描结果和已经通过读取器校验的只读观测集中查看。它不会重新发送 HID 命令，也不会因为导出而开放任何写入能力。

导出 JSON 包含：

- HID 描述符身份、连接分类、输入/输出/Feature 报告长度；
- 最近一次扫描时间和扫描错误；
- 两台设备已经观察到的电量摘要；
- ATK 已验证的 CID/MID、未经解释的身份状态字节、固件/档案索引、回报率、DPI 档位、防抖和原始设置块快照（若观测路径仍匹配）；
- F87 无线配置的已解码字段和可读帧数量；
- 当前内置官方能力目录的条目计数。

设备路径在界面和导出中均显示为“已脱敏”，不会导出原始宏动作或未经验证的设备命令。ATK 快照使用独立的 `PulseDrive.AtkCapabilitySnapshot` 私有格式；它没有导入、执行或写回路径。诊断导出只记录已有内存状态，不把超时、静态目录或合成测试数据伪装成真机成功。

实现位置：

- `app/PulseDrive.App/PulseDriveDiagnosticsWindow.cs`
- `src/PulseDrive.Core/Devices/Atk/DragonflyR1SeMouseCapabilitySnapshot.cs`

