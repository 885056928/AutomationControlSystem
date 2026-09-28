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