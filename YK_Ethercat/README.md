# YK_Ethercat

优易控 ProCon / EtherCAT 硬件底层项目，供 Motion 引用。依赖方向为 `Motion → YK_Ethercat → 官方 SDK`；本项目不反向引用 Motion、页面或运行数据项目。

## SDK 与构建

默认资料目录为 `D:\YouKong\ProCon`。`YKCat2.cs` 从 `lib/include/YKCat2.cs` 原样复制并参与编译，保留官方命名空间、签名和注释；移除 `YKCat2.Net.dll` 引用，避免同名类型重复。系统接口仍使用 `lib/include/NoSys.Net.dll`，原生库来自 `lib/x64`，x86 平台改用 `lib/x86`。托管程序集及对应目录的原生 DLL 自动复制至引用项目的构建和发布输出；仅 `YKCat2.cs` 纳入 Git，供应商 DLL 不纳入 Git；不修改供应商源码。

```powershell
dotnet build YK_Ethercat/YK_Ethercat.csproj -p:YouKongSdkDirectory=D:\YouKong\ProCon
```

更换 SDK 位置可使用 MSBuild 属性 `YouKongSdkDirectory`；选择原生库位数可使用 `YouKongNativeArchitecture=x86` 或 `x64`，必须与最终运行进程一致。显式 x86 PlatformTarget 默认选 x86，其余默认 x64。本项目不修改其他项目的平台配置。缺少官方程序集或核心原生库时构建明确报错；其他开发机和 CI 也须安装相同版本 SDK。复制 DLL 不替代厂商 Runtime、驱动和授权环境安装。

## 职责与当前边界

此项目集中维护优易控 SDK 引用，后续优易控连接、轴运动、IO 和原生资源释放代码放在这里；Motion 层负责对接既有 IMotionController / MotionControllerBase，并将厂商状态转换为项目运行快照，避免循环依赖。

本次仅建立底层项目与 SDK 依赖，尚未实现设备连接或运动控制封装，不会自动连接设备，不改变 Main 默认仿真控制器。AxisConfig 的 `AxisYK_Ethercat` 仍为配置类型名称，不自动实例化驱动。

## 本地参考资料

- `doc/index.html`、`doc/ProCon.chm`：官方帮助。
- `lib/include/YKCat2.cs`、`NoSys.cs` 及对应 XML：官方签名与注释。
- `example/vcsharp/SingleAxis/Program.cs`：单轴运动示例。
- `example/vcsharp/System/program.cs`：Runtime 加载、卸载和系统操作示例。

示例包含运动和系统复位操作，只作为资料阅读。本次验证仅构建，不执行示例、Runtime 连接或真实设备操作。
