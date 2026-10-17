# Hardware

硬件连接底层项目。

## 职责

- 定义统一硬件连接状态和生命周期接口。
- 提供串口连接封装。
- 提供 TCP 网口连接封装。
- 提供运动控制卡驱动适配接口。
- 提供硬件连接管理器统一注册、连接和断开。

## 当前实现

- `SerialPortConnection`
- `TcpConnection`
- `MotionCardConnection`
- `HardwareManager`
## 项目依赖

依赖层级为 `Motion → Hardware → YK_Ethercat → 优易控 SDK`。Hardware 直接引用 YK_Ethercat，Motion 仅通过 Hardware 获得厂商依赖，不再直接引用 YK_Ethercat。YkEthercatHardware 负责优易控 SDK 调用，连接时机由 Main 登录后的 Motion 初始化流程负责。

## 优易控硬件入口

Controllers/YkEthercatHardware 封装本机连接、轴状态和指令、数字 IO、物理字节归属回读；Models/YkAxisReadback 返回真实轴信号。Models/YkIoAddress 仅解析用户确认的优易控布局（尾号 24～31 对应卡内字节 4），通过 SDK 物理位置信息转换卡内地址为全局字节，校验目标仍属于同卡，避免不同 IO 卡地址重叠。连接内固定映射，断开后重建；构造对象不会加载原生库或连接设备。未执行真机验证。

## 指令测试会话

`Diagnostics/YkDiagnosticSession` 为独立 WPF 指令工具提供现有五类 SDK 封装的固定目录和连接生命周期，`YkDiagnosticCommand` 提供方法签名、完整 JSON 模板、类型/枚举说明及严格结构校验。只调用已封装方法，不开放任意原生调用。连接状态使用无锁快照；停止确认失败保留连接和轴归属供重试，成功断开或释放 Runtime 通道才清理归属。支持控制器连接与 Runtime 通道的分阶段操作：AttachLocalController / ConnectController → OpenRuntimeChannel → CloseRuntimeChannel → Disconnect。两类状态均使用无锁快照，库版本是唯一可在打开通道前查询的目录指令。释放通道先停止并确认本会话归属轴，失败保留资源和归属供重试；卸载成功保留控制器连接。该能力不改变 Main/Motion 现有运行行为。
