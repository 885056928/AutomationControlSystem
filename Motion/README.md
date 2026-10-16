# Motion

运动控制管理项目。

## 职责

- 定义 `IMotionController` 硬件控制抽象。
- 提供轴使能、回零、绝对运动、相对运动、停止和急停管理。
- 将控制器状态发布到 `RunTimeData.RuntimeDataStore`。
- 提供无硬件依赖的 `SimulationMotionController` 用于开发测试。
## 轴与数字 IO 控制

Main 的“轴控制”和“IO 控制”页面共用一个 MotionControlManager、RuntimeDataStore 和会话。默认 SimulationMotionController 未连接，提供 X/Y/Z 三轴、8 DI/8 DO；轴和点位数量由快照决定，可为空或使用非连续编号。页面进入及操作成功后回读，不启动后台轮询。DI 只读，DO 写入后回读确认，失败不提前显示请求值。

## 接入其他控制卡

1. 在 Motion 下继承 `MotionControllerBase`，实现 ControllerName、ConnectionState、EmergencyStopActive，以及 Connect/Disconnect/EnableAxis/Home/MoveAbsolute/MoveRelative/Stop/EmergencyStop/ReadSnapshot 对应的 `*CoreAsync` 方法。
2. 使用稳定的 AxisId 与 PointId 映射 SDK 通道，显示名称单独返回；不要假定编号连续。支持数字 IO 时重写 ReadDigitalIoCoreAsync、WriteDigitalOutputCoreAsync，不支持时沿用基类默认能力。输入点位禁止写入。
3. SDK 拒绝操作时返回 MotionOperationResult.Failed；通信及回读失败向上传播异常。成功回读必须反映实际设备状态，禁止用请求位置/输出值模拟成功。
4. 实现取消与紧急操作的设备语义。停止/急停必须可在普通操作等待完成时执行，不能等待普通操作所持的锁。驱动负责安全串行化 SDK 调用；取消等待不等于设备已经停止，释放前应按厂商要求停止并断开。
5. DisposeResourcesCoreAsync 释放 SDK 句柄等资源；基类断开失败也会执行资源释放，并汇总异常。
6. 创建 `new MotionControlManager(new VendorController(...), new RuntimeDataStore())`，通过 MainViewModel 最后一个可选参数 motionManager 注入。页面无需按厂商重写。

窗口退出和重新登录等待 ShutdownMotionAsync 完成，然后同步 Dispose 解除界面订阅。独立使用会话时同样必须 await ShutdownAsync，不能只解除通知或页面 Dispose。

当前只提供仿真子类，不包含未经验证的厂商 SDK，也未执行真实硬件验证。

## 速度运动与轴信号

MoveVelocityAsync 接受非零带符号速度，正负号表示方向；Manager 成功后回读，基类沿用连接、急停、取消和释放约束。子类可重写 MoveVelocityCoreAsync，未实现时返回不支持，既有控制器可继续使用。仿真速度运动只设置 IsMoving 与 Velocity，位置不按时间虚构；停止/急停回读后恢复静止。

轴快照的 PositiveLimit、NegativeLimit、OriginSignal 为可空信号，驱动应按实际回读映射，不提供时保留 null；OriginSignal 与 IsHomed 独立。未接入厂商 Motion 子类，不执行真实硬件验证。
