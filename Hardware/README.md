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

Controllers/YkEthercatHardware 封装本机连接、轴状态和指令、数字 IO、物理字节归属回读；Models/YkAxisReadback 返回真实轴信号。Models/YkIoAddress 按每 8 点连续编号解析优易控卡内布局（尾号 24～31 对应卡内字节 3，位偏移 0～7），通过 SDK 物理位置信息转换卡内地址为全局字节。输入、输出各自筛选模块并按物理位置从 0 编号，驱动器 IO 不参与编号，混合模块分别参与两个方向；校验目标仍属于同方向的同一张卡，避免编号错位及跨卡读写。未找到板卡时报告方向和该方向实际发现的板卡数量。连接内固定映射，断开后重建；构造对象不会加载原生库或连接设备。未执行真机验证。

## 指令测试会话

`Diagnostics/YkDiagnosticSession` 为独立 WPF 指令工具提供按 ControllerId 路由的连接生命周期和所选控制器的指令目录，`YkDiagnosticCommand` 提供方法签名、完整 JSON 模板、类型/枚举说明及严格结构校验。只调用已封装方法，不开放任意原生调用。连接状态使用无锁快照；停止确认失败保留连接和轴归属供重试，成功断开或释放 Runtime 通道才清理归属。支持控制器连接与 Runtime 通道的分阶段操作：AttachLocalController → OpenRuntimeChannel → CloseRuntimeChannel → Disconnect。两类状态均使用无锁快照，库版本是唯一可在打开通道前查询的目录指令。释放通道先停止并确认适配器记录的归属轴，失败保留资源和归属供重试；卸载成功保留控制器连接。该能力不改变 Main/Motion 现有运行行为。

## 按控制器标识分发工具操作

IHardwareController 接口定义在 Hardware，由现有 YkEthercatHardware 实现优易控适配；指令反射目录、SDK 调用、运动归属和退出停止均由适配器负责。调用顺序为 Tool → YkDiagnosticSession → HardwareManager（ControllerId）→ IHardwareController → YkEthercatHardware → YK_Ethercat → 厂商 SDK。YK_Ethercat 保持底层封装职责，不反向引用 Hardware。

会话只保存管理器和控制器标识，将连接、通道操作、执行、停止与释放交给管理器；Commands 与 AxisCapacity 均从指定控制器取得。默认构造在 Hardware 内创建管理器并注册本机优易控适配器，注入 HardwareManager 与 ControllerId 时复用已注册控制器。管理器对未知 ControllerId 明确报错，不选择其他控制器兜底；单个会话的释放只针对其指定控制器。既有通用硬件连接注册接口保持兼容。


数字 IO 映射扫描的地址边界通过 `IHardwareController.DigitalInputBitCapacity` / `DigitalOutputBitCapacity` 提供，由 HardwareManager 按 ControllerId 路由到 YkDiagnosticSession。容量来自控制器 SDK，非实际物理点数；接口默认 0 表示未提供扫描边界，不回退到优易控常量。读取映射仍走原 ExecuteCommand 路由，连接和资源归属不变。
