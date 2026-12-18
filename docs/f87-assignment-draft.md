# F87 Pro 键位指派草稿

PulseDrive 的“键位指派草稿”是主机侧私有编辑功能，不是 AULA 官方配置文件，也不是设备写入协议。

## 可编辑内容

- `KEY` 默认层和 `FN1` 层各 87 个物理 `K` 编号。
- 官方 `KB.ini` 的 KEY/FN1 原始值会作为 `OfficialRaw` 保留。
- 本机草稿可选择未指派、键盘键、鼠标按键、多媒体、组合键、宏名称和官方原始值。
- 组合键使用 `Ctrl+Alt+Delete` 形式，并要求每个键是 PulseDrive 本机支持的键名。

## 文件边界

- 文件扩展名：`.pdassign`
- `format`：`pulsedrive-f87pro-assignment-draft`
- `device`：`aula-f87pro`
- `schemaVersion`：`1`
- 最大大小：32 KiB
- UTF-8；写入使用临时文件后原子替换。
- 每层必须恰好包含 K1 至 K87，各键只能出现一次。

FN2 和 Tap 没有可靠的官方映射数据，因此不会被生成、填充或猜测。草稿窗口不会采集输入，不发送 HID，也不会调用任何设备写入接口。鼠标、多媒体、高级动作和宏值只保存为本机文本，直到获得目标键盘的真实协议、读回和回滚证据。
