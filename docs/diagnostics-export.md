# PulseDrive 诊断导出

主界面的“诊断与证据”窗口导出 `PulseDrive.Diagnostics` 私有 JSON。它用于复核本次枚举和已经在内存中解析成功的只读观测，不是官方配置档，也没有导入或写回入口。

## 观测状态

`KeyboardSettings` 与 `MouseSettings` 现在都带有：

- `Freshness = Fresh`：配置来自当前接口最近一次成功读取，且扫描和事务状态没有把它标记为过期；
- `Freshness = Stale`：对象仍可能包含上次成功读取的字段，但扫描发现接口消失、写入失败或其他错误后已失效；它只能用于审计，不能代表当前设备；
- `Freshness = Unknown`：尚未成功读取，或没有可用配置对象。

`HasValue` 用于区分“有一份可审计的旧快照”和“只有状态说明、没有配置值”。`Detail` 保留过期原因或最近一次读取状态。过期端点只导出“已脱敏（原接口可能已失效）”，不会暗示仍可操作。

当前 schema 版本为 `2`。电量观测继续使用自身的 `Fresh`、`Stale`、`Unknown` 字段；ATK 能力快照格式 `PulseDrive.AtkCapabilitySnapshot` 的 schema 不受本次诊断导出版本变化影响。

## 安全边界

- 导出内容不包含 HID 设备路径。
- 导出不会发送 HID，不执行配置档切换、恢复默认、宏写入或固件操作。
- 过期快照不会绕过主界面的写入闸门；重新读取并确认当前接口后才可再次应用设置。
