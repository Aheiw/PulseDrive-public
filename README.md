# PulseDrive

为 ATK 蜻蜓 R1 SE 长续航版鼠标与狼蛛 AULA F87 Pro 键盘重写的 Windows 控制软件。

这是一个独立的新工程。旧版位于 `[redacted local path]

## 当前状态

目前已有可运行的 WPF 设备面板、只读 HID 枚举和异步 HID 交换层。AULA F87 Pro 候选无线接口支持显式读取电量；DPI、键位、灯效、宏、写入和固件功能仍在逐项验证中。ATK 鼠标当前只显示候选接口状态。官方驱动功能范围及设备级验证状态见 [功能矩阵](docs/feature-matrix.md)。

## 构建与测试

需要 Windows 和 .NET Framework 4.8 运行时。工程不依赖 NuGet 包或 SDK；构建脚本直接调用系统 Framework C# 编译器。

```text
build.cmd
```

脚本构建桌面程序并运行核心测试。默认测试使用纯内存数据；`artifacts/tests/Release/PulseDrive.exe` 可启动 WPF 面板。测试程序显式传入 `--enumerate-hid` 可只读枚举本机候选接口；`--read-f87-battery` 仅在唯一匹配候选存在时发送一条电量查询，不写配置或固件。构建产物放在 `artifacts/`。

## 分支约定

- `clean-optimization`：设备官方功能范围内的正确性、结构、性能、稳定性、可访问性和 UI 改进。
- `experimental-features`：超出官方功能范围的新增功能与高风险实验。未经明确验证的实验不会进入稳定分支。

官方驱动本来就有的功能属于本项目的复刻目标，不会被错误归类成“实验功能”。

## 证据规则

每项设备能力分别记录官方界面证据、协议证据、离线自动化测试和真机验证。静态字符串、单次回包、设置原值写回、编译成功都不能单独证明功能已完成。

