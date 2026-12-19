# ATK Compx 界面与连接链复核

日期：2026-12-19。目标：ATK / VXE 蜻蜓 R1 SE 长续航版。
本报告补齐动态加载界面证据；修正此前只检查主 bundle 所留下的结论。
本轮仅分析官方离线文件、实现纯函数及候选只读入口，没有查询或修改硬件。

## 固定样本与复现

文件均来自 `https://v2-hub.atk.pro/assets/`，实际文件名如下。
宏编辑器本地简写为 `MacroEditorPopper-Bj0NsWEO.js`。

| 文件 | SHA-256 |
|---|---|
| `index-BE5kncBT.js` | `B52C43DA2A40FB022C3EA39C3B0B71104538CA64668D779D09410213CADC902E` |
| `DynamicConfiguration-CkbDOyGL.js` | `574068D32822A239534FB8B5072A35FE5B6771FDDA3E74764B1FC88660785258` |
| `ConfigPage-Dx0I0yd3.js` | `F9E641A1B59E947B1CDA17A88E7900392E7BC4782B4D86328CD4F22E0D409776` |
| `Auxiliary-DIRXzF2Z.js` | `EB22C5E884C0BD8ED424B4932BC126C42621A71057172DA6D957E015D9317AE2` |
| `MacroEditorPopper.vue_vue_type_style_index_0_scoped_10e6f9cc_lang-Bj0NsWEO.js` | `E14909D959B536ADE740D104CE927F6E9993C29A6844A49A03FD7DC3614995F8` |

```text
node tools/analyze-atk-official.cjs artifacts/atk-evidence/index-BE5kncBT.js artifacts/atk-evidence/verified-excerpts
node tools/analyze-atk-compx-ui.cjs artifacts/atk-evidence/ConfigPage-Dx0I0yd3.js artifacts/atk-evidence/compx-ui-excerpts
node tools/verify-atk-auxiliary.cjs artifacts/atk-evidence/Auxiliary-DIRXzF2Z.js artifacts/atk-evidence/auxiliary-excerpts
node tools/verify-atk-ui-assets.cjs artifacts/atk-evidence artifacts/atk-evidence/ui-assets-excerpts
```

所有工具先检查固定哈希，只做普通字面量、数字索引和有界表轮转处理；
不执行官方 JavaScript，不分析或重现加密机制。官方文件与派生片段在被忽略的
`artifacts/atk-evidence/`，不进入 Git。
下列偏移均为原文件解码后的零起始 JavaScript UTF-16 代码单元位置。

## 选择设备到读取配置

| 样本 / 偏移 | 官方行为 | PulseDrive 边界 |
|---|---|---|
| 主 bundle 2,606,424–2,614,596 | `requestDevice(filters)` 或 `getDevices()`，按 VID/PID 和 collection usage 匹配；创建 controller 后 `connect()` | 不把 VID/PID 或 WebHID collection 直接当 Windows 端点证明 |
| 主 bundle 956,380–957,269 | controller 构造时注册 `oninputreport`，未打开时 `device.open()` | 官方接收器监听持续存在；本工程现有 Exchange 生命周期不同 |
| 主 bundle 1,200,568–1,202,708 | `transferForResultAsync` 默认普通 `sendReport(8, data)`，待处理队列按命令匹配响应；非匹配通知另分发 | 不改成 Feature-only 报文；未知/通知帧不能当当前查询成功 |
| 动态路由 7,444 / 7,496 | `./compx-mouse/ConfigPage.vue` 明确加载 `ConfigPage-Dx0I0yd3.js` | 主 bundle 没有 UI 调用点不表示整个网页没有调用点 |
| Compx UI 152,624 | 页面挂载后先 `getWirelessMouseOnline()`，命令 `03`；有状态才加载数据 | 新增显式 `ReadConnectionAsync`，仅 0/1 被解读；未知值保留并停止 |
| Compx UI 152,835–154,900 | 先电量 `04`，再逐项调用下述配置 getter，项间等待 50 ms | 没有照抄全部启动流程或增加自动探测 |
| Compx UI 153,422 | 身份 `getMouseCIDMID()` 在多个配置读取之后 | 本工程新配置读取仍先在同事务复核身份 |

官方配置读取顺序为：

```text
03 上线查询
  -> 04 电量
  -> downLoadData(01)
  -> mouseButton
  -> beforePerformanceSetting
  -> afterPerformanceSetting
  -> currentConfigFile
  -> mouseVersion
  -> farDistanceMode
  -> mouseReportRateDpi
  -> mouseDpiConfig
  -> mouseDpiColorConfig
  -> mouseCidMid(10)
  -> mouseSilentHeight
  -> mouseDpiRGBEffects
  -> dongleLight
  -> mouseAngleSetting
  -> 仅为 class05 按键读取快捷键
```

`downLoadDriverStatus(02)` 在主 bundle 有方法定义，但本次固定 Compx UI 没有调用。
这里只记录 `01` 的调用位置，不实现它涉及的加密字段或相关机制。
所以新增预检是有限的 `03 -> 在线时10` 观察，**不是官方完整初始化复刻**，
也未证明能够解除历史接收器身份超时。键盘的连接状态机不适用于这条鼠标链。

当前本机历史描述符仍仅有 `3554:F58E`，FF02 I/O 长17、Report08；
FF04 只有 Feature 长8、Report06。官方 FF04 collection 与 Windows FF02
之间仍缺可验证映射，没有把帧大小相符当成目标链已经贯通。本轮不重复盲查设备。

## DPI、回报率与防抖

主 bundle 型号表 1,411,767 / 1,412,110 / 1,412,512 / 1,412,848
将 CID02、MID1D/1E/1F/20 的 R1 SE / SE+ 映射至 `PAW3395SE`。
Auxiliary 的上限/下限表给该 sensor `18000 / 200`，200 项离散编码表对应
50..10000、步长50；高段 double 编码产生目标范围内共277个精确值。
这由**当前网页**重新确认，不再依赖尚未重新定位的旧桌面2.3.39样本。

Auxiliary 13,174–16,915 的独立轴编码对 PAW3395SE 使用 X `0x02`、
Y `0x20` 扩展位；两轴高段同时启用是 **`0x22`**，历史代码的 `0x24` 已修复。
仍拒绝非规范扩展位和非精确可编码值；读取时校验有效、但解码未知的槽原样保留。

| X / Y DPI | 固定四字节记录 |
|---|---|
| 200 / 200 | `04 04 00 4D` |
| 10100 / 10100 | `76 76 22 47` |
| 18000 / 18000 | `D3 D3 22 8D` |
| 800 / 1600 | `12 25 00 1E` |
| 10100 / 1600 | `76 25 02 B8` |
| 800 / 18000 | `12 D3 20 50` |
| 10100 / 18000 | `76 D3 22 EA` |

Compx UI 109,000–122,000 中：

- 基础回报率为125/250/500/1000 Hz；2K/4K/8K按 `deviceType` 分支，
  不能套给当前1K接收器。主块 `0000/6` 的字段与原实现一致。
- `KeyDebounceTime` 只提供 **0/1/2/4/8/15/20 ms**，写入 A9+0 值与校验。
  候选修改和 UI 选项已收窄；读取的其他原始码仍保留，可保持不变。
- setter 的 `commandStatus != 0` 会恢复 UI 旧值，静态证实界面把零当写入成功。
  这补齐了旧内部 ACK 假设的界面证据，仍不证明目标设备已成功接受写入。

## 六槽、快捷键和宏

Compx UI 51,000–64,500 明确列出：

| 索引 | 官方物理名 | 四字节记录地址 | 快捷键两块起址 |
|---|---|---|---|
| 0 | left | 0060 | 0100 / 010A |
| 1 | right | 0064 | 0120 / 012A |
| 2 | center | 0068 | 0140 / 014A |
| 3 | side1 | 006C | 0160 / 016A |
| 4 | side2 | 0070 | 0180 / 018A |
| 5 | bottom | 0074 | 01A0 / 01AA |

这是官方 UI 的槽名和次序，尚无本机逐键物理效果验收。默认按键 getter 仍读
0060/0068/0070三个8字节块；只有显式 `ReadWithShortcutsAsync` 才为 class05
读两块10字节数据。快捷键数据为 count + 最多6条三字节事件 + 全局校验，
尾部未知字节保持原样。Ctrl+C事件顺序为修饰键按下、C按下、修饰键松开、C松开。

UI 58,701 调用 `setShortcutAction`，59,604 调用 `setMouseMacroList`，
61,840 调用 `setMouseButtonOne`。因此此前“宏 setter 没有 UI 调用”的结论已撤回。
宏不是只存在于枚举：该 UI 确实先上传事件，再建立 class06 引用。
Modifier键E0..E7映射为位掩码01..80；普通键、媒体、电源、鼠标分别走类型转换，
不使用键盘 `.pdm` 格式代替鼠标事件。

重复模式 startType 0/1/2 对应 FE/FD/FF，即松开立即停止/再按本键停止/任意键停止；
startType3直接使用 loopNumber。保留原始重复字节，实际执行语义尚待硬件。
宏编辑器7,582 / 7,852明确延迟范围1..65535、整数步长1、单位ms；UI直接传入
五字节事件末尾的16位大端字段，没有额外时间倍率。

宏 getter 仍限七槽、最多70动作；完整槽纯函数编辑限69动作：
官方70动作 setter 的383字节逻辑数据按10字节分包会触及390字节，
超过384字节槽6字节。工程没有创建宏设备写入/上传路径。

`ReadObservationAsync` 与旧 `ReadAsync` 请求次数相同，保留全部已接收EEPROM帧和状态。
奇数动作数的最后10字节块含数据校验，`DataChecksumValid` 可为真或假；
空槽和偶数动作数没有读到该字节，值为null。**这不是完整384字节槽备份**，
也不能用补零产生 `MergeSlotData` 的恢复基线。后者要求调用方已具备完整、可校验的原始槽。

## 性能、休眠与型号限制

A9+2/+6/+8 分别为 Motion Sync、直线修正、波纹控制；
UI 124,848 / 124,976 / 125,106 将开关转为 Number(bool)，即0/1。
新观察只解读0/1，其他值返回null且可取回原始字节。

UI 118,231 将 A9+4 `closeLedTime` 用作休眠选项：
`1/3/5/6/12/90/180 -> 10/30/50/60/120/900/1800 秒`。
部分sensorModel分支还更新B3+2的使能和B3+4的计时；不能仅由字段名推定目标固件行为。
`ReadExtendedPerformanceAsync` 只接受F58F候选，先复核官方身份，再读A9/B3，
保留B3移动关灯/传感器休眠/模式/RF的全部原始码和状态，不发送设置。

传感器模式、高级LOD及扩展性能UI存在sensor/model/firmware gates。
Auxiliary 10,773–12,056 的版本表不包含R1SE的四组MID。
PAW3395SE不能仅因通用界面有模式或灯效枚举就被标记为全部支持。
本批次未开放RGB、LOD、RF、远距离、配对、重置、固件或档案写入。

## 验收分层

| 层级 | 当前结论 |
|---|---|
| 官方证据 | 当前固定网页样本的调用链、字段、槽和取值可复查 |
| 离线实现 | DPI/快捷键/完整宏槽纯函数、显式只读观测、身份与事务边界已有fake测试 |
| 设备回读与恢复 | 无目标成功回包；完整基线、持久可校验备份、恢复入口与跨实例中断禁写待完成 |
| 物理效果与断电保存 | 尚未验证，不从测试断言数推导完成 |

公开普通设置及DPI写入门仍固定关闭。所有新增读操作为显式API，未接入自动轮询，
本轮没有运行它们的真机路径。最终构建结果、共享文件冲突及后续集中设备验收见
[并行交接](atk-parallel-handoff.md)。
