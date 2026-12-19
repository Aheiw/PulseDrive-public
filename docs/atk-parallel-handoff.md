# ATK 鼠标并行交接

日期：2026-12-19。分支：`codex/atk-mouse-parallel`。
基点：`433ff3efb87d849e6bd3bfe47e864a2c0296ee51`。
代码与证据提交：`1e2cf8e`（Correct ATK EEPROM reads and gate unverified device writes）。
此后仅追加本交接文档；最终交接以该分支 HEAD 为准。

本批次是可审查的离线修正，**不代表整只鼠标完成验收**，不得提前据此执行“双方完成后合并”。
键盘主目录的未提交修改没有被更改、提交、回退或覆盖。本分支没有自行合并。

## 已确认与修正

- 当前网页官方样本重新下载，哈希与旧笔记相同；补了不执行下载脚本的固定样本分析器，
  输出报文、地址表、字段、按键/宏调用链及型号表的原始 UTF-16 偏移。
- 修复实质协议错误：宏 EEPROM 读取应为 `08`，原 `06` 是配对结果查询。
  固定报文样例与测试能直接捕获旧错误，命令目录和文档同步更正。
- 新增 F58F 六条按键记录的身份门控只读服务；校验总帧与每条四字节记录，
  保留未知类、原始字节和响应状态。离线可生成禁用、普通鼠标、DPI、滚轮、
  回报率循环及宏引用记录；只合并指定一条，未开放设备写入。
- 宏读取器也在同一事务内重新识别官方 R1 SE / SE+ 身份，不只依赖 UI 早前的身份。
- 官方性能块 Motion Sync、熄灯计时、直线修正、波纹控制的字段偏移已对应；
  设置对象和能力快照保留原始码及两块响应状态，不猜开关/单位，不将未知状态当 ACK 成功。
- 关闭通用参数/逐档 DPI 的公开 `ApplyAsync` 及 UI 应用按钮。候选事务改为 internal，
  仅测试程序集通过 `InternalsVisibleTo` 调用，不提供客户端绕过参数。
- 候选事务取消或超时不会回滚尚未发送的写入；备份前重查 deadline/cancel；
  回滚失败后停止继续写其他块，保留备份。真实设备不执行这些候选写入。

完整官方证据与分连接模式对照：
[atk-official-review-2026-12-19.md](atk-official-review-2026-12-19.md)。

## 验证结果

| 命令/检查 | 实际结果 |
|---|---|
| `cmd /c build.cmd` | Windows Core、HID、测试、WPF 编译通过；7,872 条断言 |
| `PulseDrive.Core.Tests.exe --test-atk` | 1,103 条 ATK 离线断言 |
| `pwsh -NoProfile -File tools/verify-build-manifest.ps1` | 124 个 C# 文件与 124 个显式构建路径完整 |
| `node tools/analyze-atk-official.cjs ...` | 固定 SHA256、7,719 字符串、452 次有界轮转、5 个区段及型号引用 |
| `git -c core.whitespace=cr-at-eol diff --check` | 通过；保留各既有文件的原始换行风格 |
| HID 枚举 | 当前仅 F58E 接收器；FF02 I/O 长度17、ID08；FF04 Feature长度8、ID06 |
| `PulseDrive.Core.Tests.exe --read-atk-identity` | 一次输入超时，无重试，没有得到身份 |
| `PulseDrive.Core.Tests.exe --read-atk-buttons` | F58F 候选数0，HID查询前跳过 |

最终可运行产物：`artifacts/tests/Release/PulseDrive.exe`。
官方样本与分析输出：`artifacts/atk-evidence/`，已被 Git 忽略，没有提交官方代码或设备数据。
本轮没有设置写入、固件、配对、恢复出厂，也没有产生设备恢复备份。

## 合并时的共享文件

以下文件由键盘主对话统一审查，避免用本分支旧基线整文件覆盖键盘修改：

| 文件 | 本分支改动 |
|---|---|
| `app/PulseDrive.App/MainWindow.cs` | 仅鼠标参数编辑/应用按钮的路径门控及禁用原因 |
| `tests/PulseDrive.Core.Tests/Program.cs` | ATK 专项入口、按钮诊断入口、新测试注册；原鼠标事务测试改调 internal 候选入口 |
| `build.cmd` | 显式加入 Core AssemblyInfo、按键 codec/reader 和按键测试；不删除原有源文件 |
| `src/PulseDrive.Core/AssemblyInfo.cs` | 新增测试程序集 friend；若主分支已有则合并属性，不能重复定义 |
| `src/PulseDrive.Core/Devices/Atk/DragonflyR1SeCommandEvidenceCatalog.cs` | 只修 ATK 06/08 记录；F87 overload 与共享覆盖算法未改 |
| `tests/PulseDrive.Core.Tests/AtkOfficialFeatureCatalogTests.cs` | ATK 状态计数变为待硬件7、待协议8，其余 ATK 值不变；F87 期望未改 |
| `README.md`、`docs/feature-matrix.md`、`docs/protocol-evidence.md` | 仅补鼠标更新说明与旧协议纠错，键盘段落未改 |

其余更改均在 ATK 专属协议、服务、窗口、测试或 `docs/atk-*` 与分析工具。
没有修改 `HidEndpoint.cs`、`WindowsHidEnumerator.cs` 或任何 F87 专属文件。
读取报告 ID 时仅加载键盘工作区已有编译产物；合并后的公共枚举器仍由键盘主对话负责。

## 未完成与下一步

- 当前接收器身份仍超时；不能确认型号、配置、按键、宏或恢复。不要反复要求用户唤醒。
- 旧桌面 HUB 2.3.39 样本位置未知；DPI 277 值/18,000上限仍为历史证据候选，需要重新定位
  原样本再给出当前可复查位置，不能套用其他型号或 Holtek A6。
- 按键六槽的物理对应、快捷键动作、宏延迟单位/执行语义、宏 setter 容量边界、
  其他性能/休眠/灯效设置的目标取值仍未完整确认。
- 公开写入重新开放前必须补齐当前型号路径、ACK 语义、严格可恢复备份格式/恢复入口、
  中断事务跨服务禁写与受控读回恢复；本批次没有宣称这些已完成。
- 设备改键、宏上传、板载档切换、持久保存、实际效果均未通过验收。

现在不要求人工操作。以后确需设备确认时集中一轮：先在用户方便时提供一次有线连接，
程序自动完成身份及可证实的只读基线；完整备份/恢复实现及验证通过后，才临时修改一个
非主键并立即读回恢复。最后集中验证侧键、DPI、宏等代表项的物理效果，必要时追加一次
断电保存；不要先要求逐键测试或恢复出厂。整只鼠标与键盘均按各自清单验收后，才做最终合并。
