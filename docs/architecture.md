# 架构边界

```text
WPF Shell / Views (device status panel implemented)
        |
Application services and operation state (not yet implemented)
        |
Device adapters (F87 Pro wireless battery reader implemented; other capabilities pending)
        |
Protocol codecs <---- deterministic packet fixtures (battery and snapshot framing implemented)
        |
IHidTransport contract
        |
Windows HID enumeration and overlapped exchange (implemented; battery query only)
        |
Device setting writes (not implemented)
```

- Views 只呈现可观察状态和提交用户意图，不构造报文、不持有 HID handle。
- 每台设备适配器拥有型号/连接方式/固件能力表；协议字段不跨设备猜测共用。
- HID transport 负责枚举、句柄生命周期、并发仲裁、超时和取消，不解释业务 payload。
- VID/PID/Usage Page/Usage 组成的描述符标识只能用于分类，可能重复；实际操作必须绑定已枚举的具体接口句柄。
- 协议 codec 是纯函数，输入/输出 byte 数组；离线测试覆盖正常、损坏、截断、乱序和边界。
- Application service 管理单设备事务、备份和重读验证，并把明确结果返回 UI。
- 高风险写入不得与电量轮询并发；连接消失时取消所有待处理操作并释放句柄。

新代码目标是明确的组件边界，不为尚未测出的协议预造泛化框架。

