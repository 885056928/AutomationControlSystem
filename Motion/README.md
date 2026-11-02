# Motion

运动控制管理项目。

## 职责

- 定义 `IMotionController` 硬件控制抽象。
- 提供轴使能、回零、绝对运动、相对运动、停止和急停管理。
- 将控制器状态发布到 `RunTimeData.RuntimeDataStore`。
- 提供无硬件依赖的 `SimulationMotionController` 用于开发测试。
## 轴与数字 IO 控制

Main 的“轴控制”和“IO 控制”页面共用一个 MotionControlManager、RuntimeDataStore 和会话。Main 登录后按 ControllerId 连接所需控制器，显式配置 Simulation 时才创建配置对应的仿真轴和点位；独立 SimulationMotionController 仍提供 X/Y/Z 三轴、8 DI/8 DO 默认示例；轴和点位数量由快照决定，可为空或使用非连续编号。页面进入及操作成功后回读，不启动后台轮询。DI 只读，DO 写入后回读确认，失败不提前显示请求值。

## 接入其他控制卡

1. 在 Motion 下继承 `MotionControllerBase`，实现 ControllerName、ConnectionState、EmergencyStopActive，以及 Connect/Disconnect/EnableAxis/Home/MoveAbsolute/MoveRelative/Stop/EmergencyStop/ReadSnapshot 对应的 `*CoreAsync` 方法。
2. 使用稳定的 AxisId 与 PointId 映射 SDK 通道，显示名称单独返回；不要假定编号连续。支持数字 IO 时重写 ReadDigitalIoCoreAsync、WriteDigitalOutputCoreAsync，不支持时沿用基类默认能力。输入点位禁止写入。
3. SDK 拒绝操作时返回 MotionOperationResult.Failed；通信及回读失败向上传播异常。成功回读必须反映实际设备状态，禁止用请求位置/输出值模拟成功。
4. 实现取消与紧急操作的设备语义。急停保持应立即生效，并在当前不可中断的 SDK 调用结束后停止；排队普通指令必须在 SDK 下发前重新检查急停。驱动负责安全串行化 SDK 调用；取消等待不等于设备已经停止，释放前应按厂商要求停止并断开。
5. DisposeResourcesCoreAsync 释放 SDK 句柄等资源；基类断开失败也会执行资源释放，并汇总异常。
6. 创建 `new MotionControlManager(new VendorController(...), new RuntimeDataStore())`，通过 MainViewModel 可选参数 motionManager 注入；默认启动注册入口为 Main/Startup/MotionStartupConfiguration.CreateDefaultRegistrations。页面无需按厂商重写。

窗口退出和重新登录等待 ShutdownMotionAsync 完成，然后同步 Dispose 解除界面订阅。独立使用会话时同样必须 await ShutdownAsync，不能只解除通知或页面 Dispose。

现提供 SimulationMotionController、YkEthercatMotionController 和 ConfiguredMotionController；厂商调用经 Hardware 门面接入，未执行真实硬件验证。

## 速度运动与轴信号

MoveVelocityAsync 接受非零带符号速度，正负号表示方向；Manager 成功后回读，基类沿用连接、急停、取消和释放约束。子类可重写 MoveVelocityCoreAsync，未实现时返回不支持，既有控制器可继续使用。仿真速度运动只设置 IsMoving 与 Velocity，位置不按时间虚构；停止/急停回读后恢复静止。

轴快照的 PositiveLimit、NegativeLimit、OriginSignal 为可空信号，驱动应按实际回读映射，不提供时保留 null；OriginSignal 与 IsHomed 独立。优易控子类返回 SDK 实际信号，未执行真实硬件验证。

## 配置路由与优易控驱动

ConfiguredMotionController 延迟创建启动注册表，依 ControllerId 串行连接、按逻辑轴名和输出完整编号路由；失败回收已连接控制器，急停和释放逐个尝试并汇总错误。YkEthercatMotionController 经 Hardware 调用本机 Runtime，实际轴号来自 AxisNo；只在同步 SDK 边界切换线程，关闭等待已进入调用完成。急停保持不能由重连清除，排队指令下发前重新检查。优易控回原使用控制器现有参数，运动仅替换本次输入速度，不自动持久化或下发整份速度 JSON。

运行快照包含连接时 ControllerId，优易控轴还包含实际 AxisNo；页面配置换卡或换轴后拒绝匹配旧连接。IO 卡内地址规则、Runtime 物理映射和启动行为见根 README 的“登录后初始化轴、IO 与控制器”。

## 设备业务模块

`MainModules` 存放主模块及保留的一级模块（共 10 个类），命名空间为 `Motion.MainModules`；`SubModules` 存放子模块（共 15 个类），命名空间为 `Motion.SubModules`。AlignerChipModule、FlipperToMainModule、SD5SModule 已从 MainModules 移入 SubModules，并同步修改命名空间；下方保留业务逻辑层级说明，不据文件位置另行指定上级模块。每个模块独立一个同名 C# 文件，中文注释说明用途及所属层级，类名称沿用需求中的拼写。

公共基类位于 `Abstractions/ModuleBase.cs`，完整类型名为 `Motion.Abstractions.ModuleBase`。该类为抽象类，主模块及所有一级、二级和以下模块（共 25 个类）统一直接继承它。基类提供每个模块实例独立的循环线程及初始化、启动、协作退出和异步释放入口；构造时不启动线程。

逻辑层级如下（二级及以下类统一放在 SubModules，不额外创建多层目录）：

```text
MainModule（主模块）
├─ FTMeasureHigh（副塔测高）
├─ MTMeasureHigh（主塔测高）
├─ FTNozzleCheck（副塔吸嘴检测）
├─ MTNozzleCheck（主塔吸嘴检测）
├─ WaferLoadUnLoad（上下料）
├─ FlipperModule（副塔）
│  ├─ PickChipModule（挑料）
│  ├─ IDBModule（正面检测）
│  └─ FlipperToMainModule（副塔向主塔交接）
├─ MainTowerModule（主塔）
│  ├─ MainToFlipperModule（主塔向副塔交接）
│  ├─ AlignerChipModule（校正）
│  ├─ SD5SModule（SD5S）
│  ├─ BraidModule（编带）
│  │  ├─ DropChipModule（放料）
│  │  ├─ PDBModule（背面检测）
│  │  ├─ SealingFilm（封合）
│  │  ├─ SDBModule（封合检测）
│  │  ├─ CutBraidModule（切带）
│  │  ├─ LoadBraid（放卷）
│  │  └─ UnLoadBraid（收卷）
│  └─ ClearModule（清料）
├─ DebugModule（调试）
└─ MonitorModule（硬件）
```

当前提供模块类骨架、层级说明、公共集合和各模块的私有集合。MainModule 初始化时登记并初始化 9 个一级模块，副塔同时登记并初始化其三个子模块，主塔登记并初始化其五个子模块；其余模块的下级业务组合及具体设备动作尚待补充。现有控制器、轴/IO 路由和启动流程保持原有行为。

## 模块循环线程

每个 ModuleBase 实例在构造时不创建线程，调用 Initialize() 或 Start() 后创建一个具名后台 Thread。重复启动不会额外创建线程，正常退出后可通过 Start() 重新创建线程。所有 25 个业务模块继承这一能力；显式构造 ModuleCollection 会创建全部模块，Main 程序登录后、显示主窗口前，待运控初始化成功或确认无设备配置后，自动初始化主模块及其私有的 9 个一级模块；副塔下属三个及主塔下属五个 SubModules 模块随所属塔模块递归启动，编带下属七个工位随编带递归启动，默认公共集合中全部 25 个业务模块均接入整机初始化链路。

- Initialize()：先依次初始化私有 Modules 集合中的全部模块，再启动当前模块的循环线程。
- Start()：启动；线程仍在运行时直接返回，退出等待期间拒绝重新启动。
- ExitAsync()：请求协作取消并等待单轮业务、取消回调和线程实际结束，并发调用共用退出任务。默认最多等待 5 秒；超时报告 TimeoutException，保留未结束的线程及资源，可在业务解除阻塞后再次等待退出。
- DisposeAsync()：阻止再次启动，等待自身线程及取消回调退出后，递归释放私有集合中的模块；支持 await using，超时后可重试。
- IsRunning：线程是否仍存活；LastException 保存本次循环的最近异常。循环异常会停止线程，并由 ExitAsync 重新抛出，下一次启动时清空旧异常。

循环每完成一轮业务后等待 10ms，该等待可被退出信号立即中断，不以延时猜测业务是否结束。子类通过状态对应的 ExecuteHome、ExecuteBeforeRotation、ExecuteRotation、ExecuteAfterRotation、ExecuteIdle 实现阶段业务；ExecuteCycle(CancellationToken cancellationToken) 保留为状态动作之后执行的通用周期扩展。上述方法均在专用线程中同步执行，应响应取消，并为设备阻塞调用设置超时。退出等待由模块线程外的调用方 await，不应在单轮业务中等待自身退出。UI 更新继续遵守 WPF 的线程约束。

调用示例：

```csharp
await using var module = new MainModule();
module.Initialize();

// 业务退出时等待循环真正结束，之后仍可按需重新 Start。
await module.ExitAsync();
```

基类控制模块线程生命周期及状态分发，阶段业务仍由具体模块实现；现有硬件连接、轴/IO 指令和程序启动顺序不受影响。模块真正接入整体运行流程后，应在释放其硬件依赖前等待模块退出。

## 模块状态与动作分发

`Models/ModuleState.cs` 定义 10 个状态，模块初始为 Idle（空闲）。每轮循环先根据 State 分发阶段动作，再执行原有 ExecuteCycle 通用周期扩展；重写 ExecuteCycle 不会绕过状态分发。

| 执行状态 | 中文含义 | 子类动作入口 | 完成状态 |
|---|---|---|---|
| Homing | 回零中 | ExecuteHome | HomingCompleted（回零完成） |
| BeforeRotation | 旋转前 | ExecuteBeforeRotation | BeforeRotationCompleted（旋转前完成） |
| Rotating | 旋转中 | ExecuteRotation | RotationCompleted（旋转中完成） |
| AfterRotation | 旋转后 | ExecuteAfterRotation | AfterRotationCompleted（旋转后完成） |
| Idle | 空闲 | ExecuteIdle | IdleCompleted（空闲完成） |

五个动作方法均接受 CancellationToken，返回 true 表示阶段真实完成并进入对应完成状态，返回 false 表示未完成、下一轮继续调用。子类需自行区分首次下发和后续状态回读，避免每轮重复下发同一设备指令。基类回零和三种旋转动作默认为空流程完成并返回 true，具体设备动作由子类重写；空闲动作默认返回 false；完成状态只驻留，不重复动作，也不自动串联下一阶段。

通过 ChangeState(ModuleState) 请求切换。未启动时直接设置初始状态；运行时在当前单轮动作返回后的下一轮开始处理，State 在生效前仍显示原阶段。相同当前状态或相同待处理请求合并；已有不同待处理请求时再次请求其他状态会明确报错，避免阶段被悄悄替换。上层通常检查对应完成状态后再请求下一阶段；该入口不替代设备取消或业务互锁。

动作期间收到的请求不会被旧动作的完成结果覆盖。退出和故障会丢弃尚未处理的切换请求，重启不恢复旧队列；当前状态保留，可在退出后显式 ChangeState 再启动。取消或动作异常不写入完成状态，异常沿用 LastException 和 ExitAsync 的错误传播机制。退出过程中及释放后拒绝新的状态切换。

使用示例：

```csharp
await using var module = new FTMeasureHigh();
module.ChangeState(ModuleState.Homing);
module.Initialize();

// 在上层流程的周期内检查阶段完成，再显式请求下一阶段。
if (module.State == ModuleState.HomingCompleted)
{
    module.ChangeState(ModuleState.BeforeRotation);
}

await module.ExitAsync();
```

当前具体模块尚未实现实际设备阶段动作。MainModule 当前回零代码执行到末尾后转入 HomingCompleted，附属模块未重写的回零和三种旋转动作默认完成，空闲动作默认等待，不自动下发设备回零或旋转指令。

### MainModule 流程入口

MainModule 显式重写 Initialize()、ExecuteLoopAction(ModuleState, CancellationToken)、ExecuteHome(CancellationToken) 和 ExecuteRotation(CancellationToken)。Initialize 沿用基类启动本模块循环线程；回零及旋转中动作分别由 Homing、Rotating 状态自动分发，可通过 ChangeState 请求进入。初始化不自动回零或旋转，私有集合中已登记的模块先于主模块线程启动。

主模块当前回零代码执行结束后返回 true，由基类置为 HomingCompleted，后续循环保持完成状态；主模块运行入口按子模块三阶段持续循环，不因完成一轮进入 RotationCompleted。实际轴号、设备回零顺序及旋转完成条件尚未指定，后续接入设备流程时必须在设备动作确认完成后才返回 true。基类 Initialize 允许重写，通过 ModuleBase 引用初始化主模块时同样执行主模块入口。

MainModule 通过重写循环单轮业务入口 ExecuteLoopAction 判断是否回零（Homing）和是否运行（Rotating），分别执行 ExecuteHome 和 ExecuteRotation；其他状态保持等待，不自动执行旋转前、旋转后或空闲动作。阶段判断依据仍为基类传入的状态快照；IsRunPaused 在基类中递归暂停三个旋转阶段动作，不改变执行阶段；IsRunning 仍表示循环线程存活。完成状态不重复执行动作，线程取消、异常、10ms 周期间隔及状态完成回填仍由基类统一处理。其他模块沿用基类原有五阶段分发，ExecuteCycle 通用周期扩展仍在判断之后每轮执行。

全部 25 个具体业务模块均显式重写 Initialize()，调用 base.Initialize() 依次初始化自己集合中的模块，再启动自身循环线程；重复初始化不额外创建线程，初始化不自动下发设备动作。每个模块的 Modules 集合独立保存，默认均为空。

## 模块名称与集合

`ModuleBase.Name` 为只读名称，取具体类名，例如 MainModule 的名称为 "MainModule"。`Models/ModuleNames.cs` 提供全部 25 个模块的同名字符串常量，使用 nameof 与对应类名保持一致。

`Services/ModuleCollection.cs` 实现 IReadOnlyDictionary<string, ModuleBase>，构造时创建全部 25 个模块，支持字符串索引、ContainsKey、TryGetValue 及遍历。名称区分大小写；未知名称的索引访问抛出 KeyNotFoundException，TryGetValue 返回 false。调用方通过只读字典访问注册项，主模块初始化时可补齐缺少的一级模块；同一集合重复查找返回同一实例，不同集合各自持有独立实例。

```csharp
using Motion.Models;
using Motion.Services;

await using var modules = new ModuleCollection();
var main = modules[ModuleNames.MainModule];
var sameMain = modules["MainModule"]; // 与 main 是同一实例。
main.Initialize();

if (modules.TryGetValue("FlipperModule", out var flipper))
{
    flipper.Initialize();
}
// 离开作用域时 await DisposeAsync，等待集合内所有模块退出并释放。
```

集合创建时不启动模块线程，调用方按需要初始化；Main 程序的 MainViewModel.Modules 保存当前登录会话的公共集合，并在运控初始化确认后调用主模块的 Initialize(modules)，同时登记公共及私有集合并初始化其下所有模块。集合负责其模块的资源释放：DisposeAsync 逐个等待模块退出，一个模块失败仍尝试其余模块，最后汇总带模块名称的异常；超时不强杀线程，可再次调用释放重试。已释放的模块不允许重新启动。

### 主模块初始化注册一级模块

每个 ModuleBase 实例均有独立的 `Modules` 私有模块集合，初始为空，不包含自身，也不与其他模块共用集合容器。私有集合只保存当前模块直接管理的模块；公共集合保存统一按名查找的实例。同一模块同时出现在两个集合时，引用的是同一个对象，不重复创建。

MainModule.Initialize(ModuleCollection modules) 接收调用方管理的公共集合，将 MainModules 文件夹中的其他 9 个模块同时登记到公共集合和主模块的 Modules：FTMeasureHigh、MTMeasureHigh、FTNozzleCheck、MTNozzleCheck、WaferLoadUnLoad、FlipperModule、MainTowerModule、DebugModule、MonitorModule。已有实例及其状态保持不变，不重复登记自己，副塔另外登记挑料、正面检测和交接三个子模块，主塔另外登记交接、校正、SD5S、编带和清料五个子模块；其他一级模块不自动配置下级模块。

登记完毕后调用 Initialize()，由基类依次初始化私有集合中的全部模块，再启动当前模块线程；各模块同样遵循这个规则，因此已配置的子模块集合会递归初始化。Start() 和 ExitAsync() 仍只管理当前模块线程。某个子模块初始化失败会立即抛出，当前模块不继续启动；此前已启动的子模块仍由 DisposeAsync 回收。

```csharp
using Motion.Abstractions;
using Motion.MainModules;
using Motion.Services;

await using var commonModules = new ModuleCollection(Array.Empty<ModuleBase>());
await using var main = new MainModule();
main.Initialize(commonModules);

var flipper = main.Modules["FlipperModule"];
var sameFlipper = commonModules["FlipperModule"]; // 同一个已初始化的实例。
// main.Modules 有 9 个模块；flipper.Modules 是另一个独立集合，目前为空。
// 离开作用域先释放 main 及其子模块，再释放公共集合。
```

ModuleCollection(IEnumerable<ModuleBase>) 支持显式提供初始实例或空集合；无参构造仍默认创建全部 25 个模块，各模块自身的 Modules 则全部为空。使用默认完整集合时，可通过 `((MainModule)commonModules["MainModule"]).Initialize(commonModules)` 初始化其中的主模块；它的私有集合只加入上述 9 个实例，其他 15 个 SubModules 模块不被自动启动。

其他模块可在自己的初始化流程中使用基类 `RegisterModule<TModule>(commonModules, name)` 同时登记公共及私有集合，再调用 base.Initialize()。公共集合与私有集合必须不同；同名的不同类型或不同实例会明确报错，避免串用其他集合的模块。集合开始释放后不再接受新登记。

父模块的 DisposeAsync 等待自身线程及取消回调结束后，再递归释放私有集合；自身退出超时时保留子模块，避免正在运行的父模块访问已释放对象。公共集合再次释放同一实例是安全的；模块循环故障仍会回收子模块并保留原始异常，多处故障汇总报告，资源尚未释放完毕时可重试。Main 程序现已接入上述模块初始化与释放流程，模块中的实际设备阶段动作仍待实现。

## Main 程序启动接入

登录成功后、显示主窗口前调用 MainViewModel.InitializeMotionAsync，先完成轴、IO、控制器连接及状态回读，再使用当前会话公共集合中的 MainModule 调用 Initialize(Modules)。未配置需要连接的设备也允许初始化业务模块；连接失败、用户已退出登录或关闭已开始时不启动业务线程。初始化复用同一任务，不重复连接或创建模块线程，也不自动回零或运动。

主模块初始化失败时立即回收此前已启动的模块，将模块失败原因交给登录页显示，并将详情写入 ModuleStartup 日志，不显示未就绪的主窗口。MainViewModel.Modules 提供公共模块按名查找；其中 MainModule.Modules 仅保存自己管理的 9 个一级模块，并与公共集合共享实例。

窗口关闭及重新登录先阻止新的界面运控操作，等待全部业务模块及其取消回调退出，再关闭运控会话与控制器，并等待启动流程结束后允许窗口退出。模块退出失败或超时时，窗口保留并显示错误，允许再次关闭以重试；底层运控释放失败仍沿用已有记录错误后退出的行为。每次重新登录使用新的 MainViewModel 与模块集合。同步 Dispose 只解除界面订阅，调用方仍须先 await ShutdownMotionAsync。

## 主界面整机复位与开始

Main 主界面右侧“整机复位”（Reset）和“开始”（Start）继续通过 SpecialActionCommand 进入 MainViewModel。执行时重新核对对应权限，整机复位请求当前公共集合内 MainModule 的 Homing 状态，开始请求 Rotating 状态。请求由主模块循环线程在下一轮应用，分别进入 ExecuteHome、ExecuteRotation，不在界面线程直接调用轴或控制器指令，也不直接切换一级模块的阶段。

按钮要求主模块初始化成功、循环线程仍存活，且会话未关闭、未重新登录。初始化、退出及权限变化会通知按钮刷新，主界面已有的 1 秒时钟同时检查线程状态；即使直接调用命令也会再次校验。重复请求沿用 ModuleBase 的状态合并规则，待处理状态冲突等异常在底部显示实际原因并记录日志；成功只提示回零或运行请求已受理，不代表动作完成。单步现在请求当前循环结束后暂停，清报警、停止供料保留原有处理。

当前 MainModule.ExecuteHome 与 ExecuteRotation 尚未接入实际轴号、动作顺序和完成条件；ExecuteHome 完成当前代码流程后返回 true 并进入 HomingCompleted，ExecuteRotation 按旋转前、旋转中、旋转后顺序调度主塔和副塔并持续循环。流程入口不新增实际设备指令；主界面开始仍遵循启动后必须整机复位成功的互锁。

主模块回零完成后复用基类的 HomingCompleted 驻留状态，不在 ExecuteHome 内另外排队 ChangeState，也不自动切回 Homing。后续循环不重复调用回零函数；只有再次明确请求 Homing（例如再次点击整机复位）才执行新一轮。取消或异常沿用基类处理，不写入完成状态。这里的完成表示当前已编写的流程结束，尚未实现的设备轴动作不因此被视为已回原。

## 复位等待与进度弹窗

MainModule.ExecuteHome 在本模块线程中使用可取消等待停留 5 秒，取消后立即退出且不增加 HomeCompletionCount。附属模块全部完成本轮回零后返回 true，基类统一增加完成计数并转入 HomingCompleted。等待是当前需求指定的流程间隔，不作为未来设备回零完成判断的替代。

MainViewModel 的 SpecialActionCommand 改为 AsyncRelayCommand，复位请求成功后通过 IsResetInProgress 请求主界面打开独立进度窗口。界面每 50ms 检查本次完成计数及状态，实际完成后关闭进度窗口，待该窗口退出模态循环后再打开另一个独立 TimedMessageDialog 完成窗口，由控件显示 3 秒后自动关闭或手动提前关闭，显示间隔不参与完成判断；旧 HomingCompleted 状态不能提前结束新一轮等待。等待使用 async/await，不阻塞界面。复位期间禁用重复提交，成功在底部显示整机复位完成；模块停止或异常关闭等待框并反馈真实原因。退出先取消界面等待及模块线程，等待跟踪任务完成后再关闭窗口。

登录页静默等待，不显示初始化提示，等待期间仍禁止重复登录。MainViewModel.IsStartupReady 表示运行资源已准备就绪，登录流程 await InitializeMotionAsync 后检查该状态，再创建并 Show 主窗口；原 ContentRendered 初始化入口已移除。该状态与角色权限分开，具备 Reset/Start 权限的用户首次看到窗口即可操作；无权限用户正常进入但按钮保持禁用。失败后释放当前模型并留在登录页显示统一错误弹窗，确认后可重新登录创建新会话；登录窗口在准备期间关闭时会取消连接并等待正在准备的模型与任务退出。


## 附属模块回零联动

主模块回零按私有 Modules 集合向已初始化的直属附属模块请求 Homing，各模块在自己的循环线程执行回零；保留原有可取消的 5 秒流程间隔，再等待所有附属模块本轮完成计数增加且状态为 HomingCompleted，才报告主模块完成。完成计数现由 ModuleBase 统一在成功提交回零完成状态时更新，重复复位不会误用上次完成结果。公共集合中不归属主模块的模块不被触发。

附属模块停止或故障会使整机回零失败，保留模块名和原始异常；退出程序可以取消等待。ModuleBase.ExecuteHome 默认检查取消后返回 true，由循环统一切换至 HomingCompleted 并增加完成次数，因此没有专用回零动作的模块自动完成，不再阻塞整机复位。需要实际设备回零的模块重写 ExecuteHome，未完成返回 false，确认完成后返回 true；默认完成只代表空流程结束，不代表物理轴已经回零。旋转前、旋转中和旋转后空流程也默认完成；空闲动作仍默认返回 false。


## 主模块三阶段连续循环

MainModule.ExecuteRotation 从私有集合选取主塔与副塔，使用本轮固定快照调度。依次请求 BeforeRotation、Rotating、AfterRotation，每阶段只下发一次；只有主塔和副塔的 StateCompletionCount 均增加且处于对应完成状态，才推进下一阶段。旋转后两者完成后重新取得主塔与副塔快照，再从旋转前开始。主模块本身保持 Rotating，不把单轮子模块完成当作整机运行结束。

StateCompletionCount 在基类状态动作成功返回且确认未取消时与完成状态一起提交，避免误用旧的完成结果。回零或离开运行阶段会清理主模块的调度记录。EnsureChildRunning 只负责存活检查，在触发及等待期间检查所有参与模块，故障时保留原始异常；退出使用既有取消信号，不增加线程或固定业务完成延时。

ModuleBase.SetRunPaused 递归设置自身及私有子模块的协作暂停，阻止下一次旋转前/旋转中/旋转后动作调用，已进入的单轮不被强制中断；状态请求仍可生效，恢复后按原阶段和原完成基线继续，不重新下发阶段。回零与通用 ExecuteCycle 不受暂停影响，退出仍能响应取消。三个旋转空动作默认返回 true，具体模块重写动作并按真实结果返回；空闲动作仍默认返回 false。


## 单步执行一个循环

MainModule.RequestSingleCycle 在运行状态已生效或已排队时接收一次单步请求，并继续当前阶段；请求不会重置阶段或重复下发动作，也不会累计未完成的重复点击。各子模块仍按正常全员屏障推进，只有全部 AfterRotationCompleted 且本轮完成计数有效，主模块才消费请求并递归暂停自身及子模块，下一轮旋转前尚未触发。

单步指执行到当前循环末尾，已经执行的阶段不重复；在循环边界暂停时请求会执行下一完整三阶段循环。SetRunPaused(false) 的正常继续路径清除待处理单步，后续按连续模式执行；手动暂停同样撤销待处理单步，继续或再次单步可选择不同运行方式。运行模式修改与循环末尾暂停在同一锁内串行，避免继续操作与完成边界竞争导致意外暂停；锁内仅修改标志和暂停状态，不执行设备调用。

主界面通过已有 SpecialActionCommand 的 SingleStep 参数调用此入口，只有已开始运行且处于暂停、主模块就绪且具备权限时可用；单步未完成时按钮禁用。自动暂停后的主按钮文字及单步可用状态由现有一秒时钟刷新为继续及可再次单步，退出仍使用原取消和资源释放流程。


## 结束上料

主界面“停止供料”更名为“结束上料”，仅在已开始的生产流程暂停时可用。点击后使用统一确认弹窗询问“是否执行结束上料？”，选择“否”保留暂停流程，点击“继续”恢复生产；选择“是”只记录结束请求，仍保持暂停及“继续”按钮，点击“继续”后结束当前循环，触发上下料模块的下料并等待完成，全部进入空闲后结束本次生产，按钮恢复“开始”。结束等待期间禁止新的生产操作；再次开始先执行首轮旋转后，再进入完整循环。保留原有 StopFeeding 权限和命令标识，不改变已保存的权限配置。此操作结束软件流程，不替代硬件急停。


## 启动后复位限制

每次软件启动进入主界面后，“开始”保持禁用，必须先执行整机复位。只有本次整机复位完整成功且完成提示关闭后，才允许点击“开始”。再次整机复位会清除先前的成功资格，复位失败或中断不能恢复“开始”。该资格仅保留在当前会话内，不保存到本地；正常暂停、继续和结束上料不要求重复复位，原有权限校验继续生效。


## 主塔与副塔生产循环

主模块的生产旋转流程仅调度自身模块集合中的 `MainTowerModule` 和 `FlipperModule`（包括派生实现）：首轮只请求旋转后并等待完成，后续同时请求旋转前，等待两者本次旋转前完成；同时请求旋转中，等待两者本次旋转中完成；同时请求旋转后，等待两者本次旋转后完成；然后重新触发旋转前，持续循环。完成判断沿用状态与本次完成计数，避免上一轮完成状态误通过；某一模块未完成时不得推进下一阶段。其他直属模块保留初始化与整机回零行为，不再由主模块下发生产旋转阶段。单步仍在主塔、副塔完成整轮旋转后暂停，正常继续、结束上料及退出机制保持原有行为。空流程默认完成，实际设备动作由对应模块重写。


## 生产首轮仅执行旋转后

每次开始新的生产流程，主模块首轮仅触发主塔和副塔的旋转后，跳过旋转前、旋转中，并等待两者本次旋转后完成。之后从旋转前开始按三阶段持续循环。暂停、继续和单步不重置首轮状态；首轮中单步只执行剩余旋转后，后续单步执行一轮完整三阶段。结束上料后再次开始会重新执行首轮旋转后；整机复位成功才能开始的限制不变。


## 主模块完整生产流程

1. 启动时触发主塔测高、副塔测高、主塔吸嘴检测、副塔吸嘴检测，使用各检查模块的 `ExecuteRotation` 入口，等待四项本次运行全部完成。检查报错或模块停止时，保留模块名和原始错误，结束本次生产，等待所属模块实际空闲后由界面报告错误并恢复“开始”。主线程保留；用户再次开始时可重试故障检查模块。
2. 触发 `WaferLoadUnLoad` 的 `Loading`，由 `ExecuteLoad` 执行上料，确认 `LoadingCompleted` 和本次完成计数后进入旋转。
3. 主塔、副塔首轮仍只执行旋转后；后续依次执行旋转前、旋转中、旋转后，并在每个阶段等待两者完成。暂停保留当前进度，继续恢复；单步完成当前循环后暂停，不进入下料。
4. 结束上料仍须暂停时确认“是”，再点击“继续”才提交结束标志。完成当前循环后触发 `WaferLoadUnLoad` 的 `Unloading`，由 `ExecuteUnload` 下料；确认本次下料真实完成后才结束生产，所属模块转为空闲，主按钮恢复“开始”。等待下料不再使用原先固定五秒超时，关闭和重新登录仍可退出等待。

`Loading/LoadingCompleted/Unloading/UnloadingCompleted` 追加到枚举末尾，原状态数值不变。上料、下料和检查的空动作沿用默认完成约定，具体设备指令、参数、传感器条件仍需在对应模块重写实现；框架中的完成信号不代表已经操作真实设备。初始化、整机回零及启动后必须先复位的限制不变。


## 副塔模块初始化、回零与生产流程

`FlipperModule` 管理 `PickChipModule`（挑料）、`IDBModule`（正面检测）、`FlipperToMainModule`（副塔向主塔交接）。主模块初始化时先将三个子模块同时登记到公共集合和副塔私有集合，两处共享同一实例；随后按既有顺序先初始化子模块再启动副塔线程，主模块仍只直接持有九个一级模块。整机空公共集合现含九个一级模块、副塔三个子模块、主塔五个子模块及编带七个工位，共 24 个；默认公共集合仍为原有 25 个模块。独立调用 `FlipperModule.Initialize()` 会补齐自身缺失子模块，`Initialize(commonModules)` 支持公共集合；重复初始化不会创建新实例或重置正在执行的阶段。

副塔回零向三个子模块分别下发本次回零请求，只有三者本次完成次数增加且均处于回零完成状态，才报告副塔回零完成。生产按主模块下发的旋转前、旋转中、旋转后三个阶段执行：每阶段向三个子模块各下发一次同名阶段，全部完成后才反馈副塔完成，不自行跳转到下一阶段；支持首轮只执行旋转后、暂停继续、单步和再次生产。三个子模块可以在各自的阶段方法中实现对应动作，未规定实际设备步骤前不额外假定挑料、检测、交接的跨模块动作先后顺序。

等待阶段每轮先检查全部子模块线程，任一停止或故障都会保留子模块名称和原始异常向上反馈，不因其他子模块仍在等待而漏报。空闲时清除旧阶段等待记录；退出与释放沿用基类取消和递归释放机制。当前具体子模块仍为空动作默认完成，尚未接入实际轴、IO、检测算法或交接握手；流程完成不代表真实设备动作已执行。


## 主塔模块初始化、回零与生产流程

`MainTowerModule` 直接管理五个子模块：`MainToFlipperModule`（交接）、`AlignerChipModule`（校正）、`SD5SModule`、`BraidModule`（编带）、`ClearModule`（清料）。整机初始化先将五者登记到公共集合与主塔私有集合，两处共享实例，再依次初始化子模块及主塔线程；主模块仍直接持有九个一级模块。空公共集合初始化后共有 24 个模块（9 个一级模块、副塔 3 个子模块、主塔 5 个子模块、编带 7 个工位模块），默认公共集合仍为 25 个模块。支持独立初始化、公共集合初始化及重复初始化，重复调用不重置当前阶段或重复创建实例。

主塔回零下发五个子模块本次回零请求并等待全部完成。旋转前、旋转中、旋转后三个生产阶段同样各下发一次、等待五者本次状态和完成计数均符合后才报告主塔完成，主塔不自行推进到下一阶段；首轮仅执行旋转后的规则保持不变。暂停继续保留阶段进度，空闲清除旧等待记录，退出与释放沿基类机制执行。任一子模块停止或故障均保留模块名及原始异常向上报告，不因其他模块尚未完成而漏报。

主塔、副塔相同的子模块阶段等待逻辑复用 `ModuleBase.ExecuteChildrenPhase`，每个父模块独立持有阶段快照及计数基线。五个子模块目前仍是空动作默认完成，尚未指定实际轴、IO、校正、SD5S、编带或清料动作；具体设备步骤需在各自阶段方法中实现，不额外假定不同子模块的物理动作先后顺序。SD5S、编带和清料作为主塔直属子模块；编带另行登记并初始化自己的七个工位模块。


## 编带模块初始化、回零与生产流程

`BraidModule` 归属于主塔，直接管理七个工位：`DropChipModule`（放料）、`PDBModule`（背面检测）、`SealingFilm`（封合）、`SDBModule`（封合检测）、`CutBraidModule`（切带）、`LoadBraid`（放卷）、`UnLoadBraid`（收卷）。主塔登记编带模块时，将七个工位同步登记到公共集合和编带私有集合，复用同一实例；初始化顺序仍为子模块在前、父模块在后。独立 `Initialize()` 可补齐缺失工位，`Initialize(commonModules)` 可使用公共集合；重复调用不重置当前阶段或重复创建实例。

编带回零只下发一次本次回零请求，七个工位全部真实完成后才报告回零完成。生产按主塔下发的旋转前、旋转中、旋转后三个阶段调用，各阶段等待七者本次完成计数增加且均处于对应完成状态，再向主塔反馈完成；不自行跳转阶段。沿用首轮仅旋转后、暂停继续、单步及空闲清理规则；某工位停止或故障保留工位名和原始异常，退出及释放沿现有递归机制执行。

阶段等待复用 `ModuleBase.ExecuteChildrenPhase`，不新增线程或定时器来等待结果。七个工位当前仍为空动作默认完成，实际放料、视觉检测、封合、切带、放卷和收卷动作、参数及互锁需在各自阶段方法中实现；在设备步骤未明确前不假定七个工位之间的实际运动顺序或下发设备指令。
