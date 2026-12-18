# F87 Pro 配置档格式

PulseDrive 使用 `.pdprofile` 文件保存 AULA F87 Pro 2.4G 的一组已知设置。该格式由 PulseDrive 定义，不代表 AULA 官方格式，也不保证能被 AULA 官方驱动导入。

```json
{
  "format": "pulsedrive-f87pro-profile",
  "schemaVersion": 1,
  "device": "aula-f87pro-24g",
  "name": "办公",
  "settings": {
    "effectId": 1,
    "brightness": 4,
    "speed": 2,
    "spectrumMode": true,
    "sleepMinutes": 15,
    "debounceMilliseconds": 3
  }
}
```

单色灯效档案必须额外包含明确的 RGB 值：

```json
"color": { "r": 16, "g": 128, "b": 240 }
```

`color` 只用于 `spectrumMode` 为 `false` 且灯效不是关闭状态的配置。光谱和关闭状态不接受 `color` 字段。PulseDrive 不会把无法从设备读回的颜色猜成默认白色；保存单色档案前，用户必须明确输入颜色。

当前 schema 限制：

- 灯效仅接受工程已实现的普通灯效 ID；关闭为 `0`。未读懂的效果、自定义逐键效果 `21` 不可保存。
- 亮度与速度为 `0` 至 `4`。
- 休眠时间为 `0` 至 `60` 分钟。
- 防抖为 `1` 至 `5` 毫秒。
- 名称长度为 `1` 至 `64` 个字符。
- 文件最大 `16 KiB`，采用 UTF-8。导入会拒绝重复或未知字段、无效类型、未知 schema、越界数值和不支持的设备模式。

档案不存储原始 HID 帧、宏、键位映射、设备身份、电量或无法读回的逐键 RGB 数据。应用时会读取并核对当前设备基线，生成单次已知字段事务，先备份可读配置，再写入、保存并读回验证；颜色数据仍无法从设备读回验证。

逐键 RGB 编辑稿另存为 PulseDrive 私有 `.pdrgb` 文件，与 `.pdprofile` 配置档分开。它只保存本机编辑器中的完整 126 索引颜色表；载入不会应用到设备。格式和设备写入边界见[逐键颜色稿说明](f87-per-key-color-draft.md)。
