# YK_Ethercat

优易控 ProCon / EtherCAT 硬件底层项目，由 Hardware 引用，Motion 通过 Hardware 使用厂商底层能力。依赖方向为 `Motion → Hardware → YK_Ethercat → 官方 SDK`；本项目不反向引用 Motion、页面或运行数据项目。

## SDK 与构建

默认 SDK 目录为 `D:\YouKong\ProCon`。项目内官方 `YKCat2.cs` 和 `NoSys.cs` 接口源文件参与编译，不引用 `YKCat2.Net.dll` 或 `NoSys.Net.dll`，避免同名类型重复引发 CS0436。`NoSys.Net.dll` 继续由依赖收集和输出复制流程保留，不参与编译引用；原生 `NoSys.dll` 等依赖及调用保持不变。Vendor 是原项目的虚拟 DLL 分类，现已移除，不再生成 Vendor 文件夹。

项目根目录新增 `Copy-YouKongDependencies.ps1`，支持 Windows PowerShell 5.1 和 PowerShell 7。从解决方案目录执行：

```powershell
# 默认收集本机 SDK 的 x64 依赖。
.\YK_Ethercat\Copy-YouKongDependencies.ps1

# x86 依赖单独存放，不与 x64 混用。
.\YK_Ethercat\Copy-YouKongDependencies.ps1 -Architecture x86

# 更换 SDK 来源，或直接复制到已构建程序、部署目录。
.\YK_Ethercat\Copy-YouKongDependencies.ps1 -SdkDirectory 'D:\YouKong\ProCon' -Architecture x64 -DestinationDirectory 'H:\Application'
```

构建和发布会把 `Copy-YouKongDependencies.cmd`、`Copy-YouKongDependencies.ps1` 与 `YouKongDependencies-Usage.txt` 复制到引用程序（Main、YK_Ethercat.Tool）的输出根目录。双击 CMD 即可从默认 SDK 收集 x64 依赖到该程序目录，执行成功或失败都会保留窗口，按任意键关闭。CMD 仅为本次 PowerShell 进程设置执行策略，不修改系统策略。命令行可传入 `-SdkDirectory "D:\YouKong\ProCon" -Architecture x86`；在源码目录双击则沿用 `Dlls/x64` 或 `Dlls/x86` 构建缓存。需要自定义目标时，仍可在 PowerShell 调用：

```powershell
.\Copy-YouKongDependencies.ps1 -DestinationDirectory .
```

默认目标为本项目下 `Dlls/x64` 或 `Dlls/x86`，收集 `lib/include/NoSys.Net.dll` 及对应位数目录内全部原生 DLL。当前 SDK 共八个依赖：NoSys.Net.dll、YKCat2.dll、NoSys.dll、YKCatN.dll、YKGroup.dll、YKMath2.dll、NoExt.dll、Runtime.dll。脚本只复制依赖，不复制 SDK 安装环境或修改官方源文件，不连接设备。

复制前检查核心库是否存在、所有原生 DLL 的 PE 文件头和位数、目标目录是否混入其他位数；不允许目标位于 SDK 安装目录内。源包检查失败不创建目标目录。SHA256 相同的文件跳过复制，减少对已加载 DLL 的覆盖；文件占用、权限及 IO 错误明确报错，不静默忽略或自动重试。源包验证通过后发生的复制错误可能留下部分已复制文件，解决问题后可再次执行完成收集。

构建优先使用 `Dlls/$(YouKongNativeArchitecture)`，自动把依赖传递到引用项目（包括 Main、YK_Ethercat.Tool）的输出根目录和发布目录，保持 P/Invoke 加载方式。收集完成后构建不必依赖 SDK 安装路径；尚未收集时仍兼容原 `YouKongSdkDirectory` 路径。已有本地包不完整时明确报错，不混用另一套 SDK 文件。

```powershell
dotnet build YK_Ethercat/YK_Ethercat.csproj -c Release
# 自定义收集包位置或最终进程位数。
dotnet build YK_Ethercat/YK_Ethercat.csproj -p:YouKongDependenciesDirectory='H:\SDKCache\x64' -p:YouKongNativeArchitecture=x64
```

`YouKongNativeArchitecture` 支持 x86/x64，显式 x86 PlatformTarget 默认使用 x86，其余默认 x64；必须与最终进程一致。未收集时可用 `YouKongSdkDirectory` 指定备用 SDK 目录。Dlls 中的 DLL 文件被 Git 忽略，脚本与项目配置纳入 Git，供应商 DLL 不上传。真机运行仍需安装厂商 Runtime、驱动及授权环境。

脚本离线验证：`./Tests/CopyYouKongDependencies.Tests.ps1`，覆盖 x64/x86、完整复制、内容一致性、重复执行、缺失库、损坏文件和目标位数冲突；测试不加载 DLL 或连接设备。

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
├─ Controls/
│  ├─ Core/               连接生命周期、异常与参数校验
│  ├─ Axis/               轴参数和运动封装
│  ├─ IO/                 数字及模拟 IO 封装
│  ├─ System/             系统和总线参数封装
│  ├─ PDO/                PDO 读写及配置
│  └─ SDO/                SDO 命令队列
├─ Copy-YouKongDependencies.ps1
└─ Dlls/                  脚本收集的本地 DLL，不纳入 Git
   ├─ x64/
   └─ x86/
```

供应商 DLL 统一存放在 `Dlls/x64`、`Dlls/x86`，项目中的 DLL 也显示在对应的 Dlls 分类中；构建和发布输出仍在程序根目录。脚本不改动 SDK 源文件、公共接口或连接流程。

## 数字 IO 物理映射

YkIo.ReadInputLocation / ReadOutputLocation 包装官方 YKM_ReadInputLocation / YKM_ReadOutputLocation，返回全局字节所属主站、物理类型、从站和模块。卡序号与卡内地址转换在 Hardware 中完成，底层 IO 读写仍接收 SDK 全局 byteIndex 和 bitOffset，不改变厂商协议或供应商源码。

## 系统复位

YkSystem.SysColdReset(delay) 包装 YKM_SysColdReset，delay 为有限非负毫秒数，重启实时系统和 Runtime；成功后客户端立即禁止普通设备指令，但保留 SDK 资源直至显式断开，重新连接成功后恢复可用状态。YkSystem.SysWarmReset(master) 包装 YKM_SysWarmReset，校验主站枚举；复位主站 A 时按厂商定义同时复位其他节点，轴停止并关闭输出。两者沿用当前客户端的调用锁与 SDK 返回码检查，不自动重试、轮询或重连；成功返回不代表服务或总线已恢复。

`YkAxis.MoveVelocityEx` 支持随单次速度运动传入 `YKS_MoveVelocityConfig` 完整曲线，不改写默认轴参数。Hardware 将此指令启动的轴与其他运动一样纳入停止与资源释放跟踪；Tool 运动选项卡经共享会话调用。
