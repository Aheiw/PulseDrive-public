# 架构边界

```text
WPF Shell / Views (device panel, ATK settings, F87 candidate controls)
        |
Device application services (ATK settings transaction; F87 wireless candidate transaction)
        |
Device adapters (F87 Pro wireless battery/settings; ATK R1 SE settings reader/writer)
        |
Protocol codecs <---- deterministic packet fixtures (battery, snapshot, candidate F87 writes and ATK settings)
        |
IHidTransport contract
        |
Windows HID enumeration, bounded overlapped I/O, and exact-length Feature Reports
        |
Device setting writes (ATK validated blocks; F87 community-protocol candidate)
```

- Views 只呈现可观察状态和提交用户意图，不构造报文、不持有 HID handle。
- 每台设备适配器拥有型号/连接方式/固件能力表；协议字段不跨设备猜测共用。
- HID transport 负责枚举、句柄生命周期、并发仲裁、超时和取消，不解释业务 payload。
- Feature Report 使用独立的 `FeatureReportByteLength`；读取由传输层填充 byte 0 Report ID，写入要求完整定长报告。同步 Windows HID 调用运行在独立 worker。超时/取消可及时返回调用方，但不能中断已开始的 native 调用，因此同一设备路径的串行闸门保留到 native 调用和句柄清理完成。
- VID/PID/Usage Page/Usage 组成的描述符标识只能用于分类，可能重复；实际操作必须绑定已枚举的具体接口句柄。
- 描述符分类与协议权限分离：例如有线 F87 `258A:010C` 只作为设备证据显示，不会被误送进无线写入服务。
- 协议 codec 是纯函数，输入/输出 byte 数组；离线测试覆盖正常、损坏、截断、乱序和边界。
- Application service 管理单设备事务、备份和重读验证，并把明确结果返回 UI。
- `DeviceTransactionGate` 按 HID 路径串行化查询和设置事务。ATK 写入前重读基线并保存本地备份，只更新已验证字节、逐块读回验证，并在失败后按逆序尝试有界回滚。
- 桌面托盘每两分钟顺序刷新两台设备的电量；扫描或其他 HID 操作繁忙时跳过该轮，窗口隐藏时继续工作，退出时停止定时器。托盘菜单可暂停或恢复刷新；Explorer 重启后会重新注册图标，注册失败时不把窗口误隐藏。
- 诊断与证据窗口只消费主窗口已经保存的扫描和读取结果；导出时去除 HID 设备路径，ATK 能力快照按观测路径绑定，避免把不同接口或过期状态拼成一个设备结论。
- F87 快照读取器向传输层请求 10 个响应片段，只有在每帧校验和、索引范围和重复一致性都通过后，才组装并返回快照。
- F87 候选控制服务在写前复核并备份可读配置，逐帧校验 echo、保存后重读可读字段；社区资料称为 write-only 的颜色数据不能由该读回证明，异常会显式报告可能部分改变。
- 同一接口上的设备写入不得与读取操作并发；连接消失时取消待处理操作并释放句柄。

新代码目标是明确的组件边界，不为尚未测出的协议预造泛化框架。

