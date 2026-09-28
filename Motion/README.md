# Motion

运动控制管理项目。

## 职责

- 定义 `IMotionController` 硬件控制抽象。
- 提供轴使能、回零、绝对运动、相对运动、停止和急停管理。
- 将控制器状态发布到 `RunTimeData.RuntimeDataStore`。
- 提供无硬件依赖的 `SimulationMotionController` 用于开发测试。