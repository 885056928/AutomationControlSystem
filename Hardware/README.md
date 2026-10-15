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

依赖层级为 `Motion → Hardware → YK_Ethercat → 优易控 SDK`。Hardware 直接引用 YK_Ethercat，Motion 仅通过 Hardware 获得厂商依赖，不再直接引用 YK_Ethercat。此调整不自动连接设备或切换 Main 的仿真控制器。
