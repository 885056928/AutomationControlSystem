# YK_Ethercat

优易控 ProCon / EtherCAT 硬件底层项目，由 Hardware 引用，Motion 通过 Hardware 使用厂商底层能力。依赖方向为 `Motion → Hardware → YK_Ethercat → 官方 SDK`；本项目不反向引用 Motion、页面或运行数据项目。

## SDK 与构建

默认资料目录为 `D:\YouKong\ProCon`。`Vendor/Source/YKCat2.cs` 从 `lib/include/YKCat2.cs` 原样复制并参与编译，保留官方命名空间、签名和注释；移除 `YKCat2.Net.dll` 引用，避免同名类型重复。系统接口仍使用 `lib/include/NoSys.Net.dll`，原生库来自 `lib/x64`，x86 平台改用 `lib/x86`。托管程序集及对应目录的原生 DLL 自动复制至引用项目的构建和发布输出；仅 `YKCat2.cs` 纳入 Git，供应商 DLL 不纳入 Git；不修改供应商源码。

```powershell
dotnet build YK_Ethercat/YK_Ethercat.csproj -p:YouKongSdkDirectory=D:\YouKong\ProCon
```

更换 SDK 位置可使用 MSBuild 属性 `YouKongSdkDirectory`；选择原生库位数可使用 `YouKongNativeArchitecture=x86` 或 `x64`，必须与最终运行进程一致。显式 x86 PlatformTarget 默认选 x86，其余默认 x64。本项目不修改其他项目的平台配置。缺少官方程序集或核心原生库时构建明确报错；其他开发机和 CI 也须安装相同版本 SDK。复制 DLL 不替代厂商 Runtime、驱动和授权环境安装。

## 职责与当前边界

此项目集中维护优易控 SDK 引用，后续优易控连接、轴运动、IO 和原生资源释放代码放在这里；Motion 层负责对接既有 IMotionController / MotionControllerBase，并将厂商状态转换为项目运行快照，避免循环依赖。

现已提供连接、轴、IO、系统参数、PDO 与 SDO 底层封装，不自动连接设备，不改变 Main 默认仿真控制器；尚未提供 Motion 控制器适配。AxisConfig 的 `AxisYK_Ethercat` 仍为配置类型名称，不自动实例化驱动。

## 本地参考资料

- `doc/index.html`、`doc/ProCon.chm`：官方帮助。
- `lib/include/YKCat2.cs`、`NoSys.cs` 及对应 XML：官方签名与注释。
- `example/vcsharp/SingleAxis/Program.cs`：单轴运动示例。
- `example/vcsharp/System/program.cs`：Runtime 加载、卸载和系统操作示例。

示例包含运动和系统复位操作，只作为资料阅读。本次验证仅构建，不执行示例、Runtime 连接或真实设备操作。

## 封装入口

通过 `YkClient` 使用同一连接的五个入口：

| 入口 | 能力 |
| --- | --- |
| `Axis` / `YkAxis` | 使能、去使能、清报警、位置与速度回读、基础/运动参数、软硬限位、回零配置与启动、绝对/相对/速度运动、停止、位置设置 |
| `Io` / `YkIo` | DI/DO 按位与按字节读、DO 按位/字节/掩码写、输入滤波、输出保持、模拟 IO 值与参数 |
| `System` / `YkSystem` | SDK/Runtime 版本、SDK 线程 ID、系统参数读取、看门狗、总线状态与配置、硬急停参数、软件急停及解除、系统报警清除、总线事件时间 |
| `Pdo` / `YkPdo` | G 索引和对象字典读写、Tx/Rx PDO 数量与配置读取、保留 PDO 保护配置 |
| `Sdo` / `YkSdo` | 提交读/写、查询原始完成状态、查询空闲队列数 |

仅作调用方式示例（本次未执行）：

```csharp
using YK_Ethercat.Controls.Core;
using YKCat2;

using var device = new YkClient();
device.ConnectLocal(); // 仅支持本机 Runtime，使用共享内存句柄 0。
var profile = device.Axis.GetAxisProfileMotion(0);
var position = device.Axis.ReadAxisActualPosition(0);
var input = device.Io.ReadInputBit(0, 0);
var words = device.Pdo.ReadIndex(YKE_NODE.YKE_ECAT_A, 0, 0, 2);
var queueIndex = device.Sdo.BeginRead(YKE_NODE.YKE_ECAT_A, 0, 0x1000, 0, 4);
var status = device.Sdo.ReadStatus(YKE_NODE.YKE_ECAT_A, queueIndex);
if (status.valid == YKE_BOOL.YKE_TRUE)
{
    var value = status.data;
}
```

- 连接由客户端拥有，仅支持本机共享内存句柄 0。重复连接拒绝；Disconnect/Dispose 释放失败时保留待释放资源并禁止继续下发指令，允许再次调用释放。Dispose 成功后不可继续使用。
- 工程测试可分阶段使用 AttachLocalController（本机仅选择句柄 0），再 OpenRuntimeChannel（SysLoadLib）。CloseRuntimeChannel（SysUnloadLib）仅释放 Runtime 资源并保留控制器句柄；失败保留通道状态可重试。ConnectLocal 完成一体连接，不改变 Main 调用语义。GetSysVersion 允许通道未打开时查询（没有连接时用句柄 0）；GetRuntimeVersion / GetThreadID 沿用通道检查，线程 ID 直接取 SDK 返回值。
- 单客户端串行执行单次同步 SDK 调用，不启动线程、轮询或自动重试。SDK 本身的阻塞不能被此封装取消，调用方需遵守设备时序；不要在 UI 线程执行可能阻塞的硬件操作。
- 所有返回码检查成功后才返回数据；失败抛出 `YkException`，包含 `Operation` 和 `ResultCode`。DLL 缺失、位数不匹配等加载异常向上传播。调用成功仅表示 SDK 接受，不表示轴到位或输出已改变。
- PDO 数组元素是 16 位字，长度自动取元素数，不使用字节数；对象字典主索引为 16 位、子索引为 8 位。不猜测数据字节序或改变映射。调用方须使用现场已配置的主站、从站及索引。
- SDO 值使用官方 UInt32 接口，支持 1–4 字节；写入值超过宽度时拒绝发送。BeginRead/BeginWrite 返回队列索引，须后续查询 ReadStatus，仅 valid 为 TRUE 时数据有效；索引不得跨连接、主站或重连复用。没有自动等待、超时或重试，调度层应设置有界等待并处理厂商返回码。
- Axis 参数沿用官方结构体，包含内嵌数组的结构体须按官方文档完整初始化；速度、加速度、单位、软限位和回零参数由现场配置决定，封装不填默认运动参数。数字 IO 使用明确的 byteIndex/bitOffset，不解析配置 ID、线标或列表顺序，不提供 DI 强制写入。
- Disconnect/Dispose 释放通讯资源，不承诺停止正在运行的轴；调用方须先按设备流程停止并确认，再释放。系统参数设置作用于 Runtime，不自动持久化工程或本地 JSON。权限、互锁和真实回读确认由 Motion 层负责，底层封装不会代替急停安全链。

无设备测试覆盖连接资源生命周期、失败回收/重试、原始返回码传播和参数边界；尚未验证真实硬件通信、运动完成及 PDO/SDO 数据传输。

## 文件分类

```text
YK_Ethercat/
├─ Core/                  连接生命周期、异常、参数校验
├─ Axis/                  轴参数和运动封装
├─ IO/                    数字及模拟 IO 封装
├─ System/                系统和总线参数封装
├─ PDO/                   PDO 读写及配置
├─ SDO/                   SDO 命令队列
└─ Vendor/
   ├─ Source/             原样保留的官方 YKCat2.cs
   ├─ Managed/            外部 NoSys.Net.dll 的项目链接
   └─ Native/x64 或 x86/  对应位数原生 DLL 的项目链接
```

DLL 分类为项目虚拟链接，实际文件仍位于 `YouKongSdkDirectory` 对应 SDK 目录，不复制供应商安装目录到源码仓库。`Link` 指定分类位置，`TargetPath` 保持构建和发布输出中的 DLL 位于根目录，供官方 P/Invoke 正常查找。源码仅移动目录，命名空间、公共 API 与连接行为不变。

## 数字 IO 物理映射

YkIo.ReadInputLocation / ReadOutputLocation 包装官方 YKM_ReadInputLocation / YKM_ReadOutputLocation，返回全局字节所属主站、物理类型、从站和模块。卡序号与卡内地址转换在 Hardware 中完成，底层 IO 读写仍接收 SDK 全局 byteIndex 和 bitOffset，不改变厂商协议或供应商源码。

## 系统复位

YkSystem.SysColdReset(delay) 包装 YKM_SysColdReset，delay 为有限非负毫秒数，重启实时系统和 Runtime；成功后客户端立即禁止普通设备指令，但保留 SDK 资源直至显式断开，重新连接成功后恢复可用状态。YkSystem.SysWarmReset(master) 包装 YKM_SysWarmReset，校验主站枚举；复位主站 A 时按厂商定义同时复位其他节点，轴停止并关闭输出。两者沿用当前客户端的调用锁与 SDK 返回码检查，不自动重试、轮询或重连；成功返回不代表服务或总线已恢复。
