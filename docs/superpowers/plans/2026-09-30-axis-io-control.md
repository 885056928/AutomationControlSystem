# 轴控制、数字 IO 与控制卡扩展实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans for native execution, or superpowers:subagent-driven-development if the user selects delegation. 按任务完成实现及验证，使用以下复选框记录进度。

**Goal:** 在 Main 中交付适应不同轴和点位规格的轴控制、数字 IO 页面，以及可继承的控制卡基类和可运行仿真子类。

**Architecture:** Motion 承担控制器和操作，RunTimeData 承担快照，Pages 承担 MVVM 页面，Main 负责导航及会话生命周期。两个页面共享一个运控会话 ViewModel、控制器和运行状态；厂商实现通过控制器基类扩展。

**Tech Stack:** 现有 .NET 10、WPF、ObservableObject、Serilog、xUnit，不引入新包或厂商 SDK。

**Spec:** [已确认设计](../specs/2026-09-30-axis-io-control-design.md)。

## 全局约束

- 使用简体中文沟通和关键流程注释；所有新增/修改 ViewModel 保持“属性、命令、方法”分区。
- 保留现有轴接口签名、配置文件、权限键、串口/TCP/运动卡文本通讯协议以及既有用户修改。
- 初始未连接；默认仿真为 X、Y、Z 三轴，8 DI、8 DO，界面根据实际快照生成列表。
- 使用现有动态主题及 Language 中英文资源；输入只读，输出根据确认读取的状态显示。
- 不增加后台线程、周期轮询或固定延时；普通操作防止重复提交，停止和急停不等待普通操作结束。
- 不执行真实设备操作，不提交、推送或清理用户文件。

## 重点检查的边界

1. 快照中的轴/点位消失或编号不连续：保留有效选择，拒绝向已消失对象发送命令。
2. 普通运动尚未完成时急停：仍能下发急停，晚到的运动完成不能使页面误认为急停已解除。
3. 操作中权限被撤销：后续命令重新鉴权；按钮禁用不代替执行检查。
4. 输出写入或回读失败：显示失败及未确认状态，不提前显示请求值为已生效。
5. 关闭与重新登录：先取消、等待活动任务、释放一次，再完成窗口切换，并保留权限草稿离开保护。

## 任务 1：控制卡基类、数字 IO 模型和仿真实现

**文件**

- 新增 `Motion/Abstractions/MotionControllerBase.cs`。
- 新增 `RunTimeData/Models/DigitalIoDirection.cs`、`DigitalIoRuntimeState.cs`、`DigitalIoSnapshot.cs`。
- 修改 `Motion/Abstractions/IMotionController.cs`、`Motion/Services/SimulationMotionController.cs`、`RunTimeData/Models/MotionRuntimeSnapshot.cs`。
- 新增 `Tests/MotionControllerBaseTests.cs`、`Tests/SimulationDigitalIoTests.cs`。

**接口决定**

- `DigitalIoDirection`：`Input`、`Output`。
- `DigitalIoRuntimeState`：稳定 `string PointId`、`string DisplayName`、`DigitalIoDirection Direction`、`bool Value`。
- `DigitalIoSnapshot`：`bool IsSupported`、`IReadOnlyList<DigitalIoRuntimeState> Points`；不支持与支持但零点位明确区分。
- 在 `MotionRuntimeSnapshot` 增加 `DigitalIoSnapshot DigitalIo`，默认不支持，保留既有属性。
- `IMotionController` 增加 `string ControllerName` 默认实现、`Task<DigitalIoSnapshot> ReadDigitalIoAsync(CancellationToken)` 和 `Task<MotionOperationResult> WriteDigitalOutputAsync(string pointId, bool value, CancellationToken)`，后两者默认明确不支持。
- `MotionControllerBase` 的公共方法保留现有签名；分别调用对应 `*CoreAsync` 受保护方法。基类统一释放/取消检查及已连接约束；IO 核心方法为可选虚方法，其余核心方法由子类实现。停止、急停不进入普通操作等待队列。
- 仿真构造器保留已有 `axes` 可选参数，追加可选 IO 点位集合。空集合表示零点位，null 使用默认值；重复或空编号拒绝构造。

- [ ] 先写失败测试：默认 8 DI/8 DO、不同数量及非连续编号；DO 写入后回读一致；DI、未知编号、取消、急停、未连接时拒绝写入；不支持 IO；释放只执行一次且异常向上传播。
- [ ] 运行上述测试，确认失败来自缺少能力或目标行为。
- [ ] 实现基类与子类迁移，保留现有仿真轴操作语义及既有取消/急停测试。
- [ ] 运行：`dotnet test Tests/Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~MotionControllerBaseTests|FullyQualifiedName~SimulationDigitalIoTests|FullyQualifiedName~StateAndResourceTests"`。

## 任务 2：共享快照与可等待的异步命令

**文件**

- 修改 `Motion/Services/MotionControlManager.cs`。
- 新增 `Common/Mvvm/AsyncRelayCommand.cs`、`Tests/AsyncRelayCommandTests.cs`。
- 扩展 `Tests/MotionControlManagerTests.cs`。

**接口决定**

- `MotionControlManager.ControllerName` 提供控制器名称；增加同签名 `WriteDigitalOutputAsync`。刷新读取轴快照及 IO，完成后一次发布合并快照。
- 支持 IO 但读取失败时向调用方报告异常，不将失败转换为零点位或旧值已确认。失败的操作不发布请求值。
- `AsyncRelayCommand(Func<object?, Task> execute, Predicate<object?>? canExecute, Action<Exception> onError)` 实现 `ICommand`，公开 `Task ExecuteAsync(object? parameter)`、`Task? ExecutionTask`、`bool IsExecuting`、`RaiseCanExecuteChanged()`。
- `ICommand.Execute` 启动并保存可观察的执行任务；异步异常在命令边界处理并调用 `onError`。不将异步 lambda 传给现有同步 RelayCommand，不阻塞 UI。

- [ ] 先写失败测试：操作成功后合并轴/IO 状态；写入失败及回读失败不发布请求值；旧控制器默认 IO 不支持；异步命令防重复、异常反馈及执行结束恢复。
- [ ] 实现后运行：`dotnet test Tests/Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~MotionControlManagerTests|FullyQualifiedName~AsyncRelayCommandTests"`。

## 任务 3：运控会话、轴与 IO ViewModel

**文件**

- 新增 `Pages/ViewModels/MotionControlSessionViewModel.cs`、`AxisControlViewModel.cs`、`IoControlViewModel.cs`。
- 修改 `Pages/Pages.csproj`，增加 Motion 引用；RunTimeData 使用对应项目引用。
- 新增 `Tests/MotionControlViewModelTests.cs`。

**接口决定**

- `MotionControlSessionViewModel(MotionControlManager manager, IUserService users, ILogService? logs)` 统一连接状态、快照、忙碌状态、状态消息、取消源和活动任务。
- 会话提供 `Task ExecuteAsync(string permission, Func<CancellationToken, Task<MotionOperationResult>> operation, bool interrupt = false)`；普通操作忙碌时拒绝重复，停止/急停使用 interrupt 分支。操作前鉴权，完成后读取真实状态。
- 会话提供 `Task RefreshAsync(string permission)`、`Task ShutdownAsync()`；关闭先取消活动任务、等待完成，再释放管理器一次。异常记录日志并反馈，不能静默成功。
- `AxisControlViewModel(session)` 提供 `Axes`、`SelectedAxis`、字符串输入 `TargetPosition`/`RelativeDistance`/`Velocity`、轴状态和命令 `Connect`/`Disconnect`/`Refresh`/`Enable`/`Disable`/`Home`/`MoveAbsolute`/`MoveRelative`/`Stop`/`EmergencyStop`（属性均以 `Command` 结尾）。
- `IoControlViewModel(session)` 提供 `Inputs`、`Outputs`、`SelectedOutput`、IO 能力及命令 `Connect`/`Disconnect`/`Refresh`/`SetOutputOn`/`SetOutputOff`/`EmergencyStop`。
- 页级命令使用对应既有权限键。轴操作捕获当次选中稳定 ID；输入按当前文化解析，速度必须大于零。移动/回零要求轴使能。
- 两个页面共享会话，接收快照时在 UI Dispatcher 上更新集合；根据稳定 ID 保留选择。只根据确认快照刷新 DO，不做乐观开关。
- `RefreshAccess()` 同步权限和命令可用性；`Dispose()` 解除页面状态及语言订阅，不重复释放共享控制器。

- [ ] 先写失败测试，覆盖无轴/无 IO、不支持 IO、非连续 ID、选择失效、数值无效/负位置/零速度、权限撤销、异常及取消。
- [ ] 用可控制完成信号的测试控制器验证普通操作忙碌、急停及时执行及关闭等待；不用固定延时猜测完成。
- [ ] 验证两个页面的连接/急停一致、DO 失败不显示请求值、释放只执行一次、解除订阅后不更新旧页面。
- [ ] 实现并运行：`dotnet test Tests/Tests.csproj -c Release --no-restore --filter FullyQualifiedName~MotionControlViewModelTests`。

## 任务 4：页面、导航和主窗口生命周期

**文件**

- 新增 `Pages/Views/AxisControlView.xaml(.cs)`、`IoControlView.xaml(.cs)`；共享运控样式放在 `Pages/Resources/MotionControlStyles.xaml`。
- 修改 `Main/ViewModels/MainViewModel.cs`、`Main/Views/MainWindow.xaml`、`MainWindow.xaml.cs`、`Main/Views/LoginView.xaml.cs`、`Main/Main.csproj`。
- 修改 `Language/Resources/Strings.zh-CN.xaml`、`Strings.en-US.xaml`。
- 新增 `Tests/MotionControlPageTests.cs`；扩展 `Tests/MainViewModelTests.cs`。

**接口决定**

- Main 创建初始未连接仿真控制器、管理器和共享会话，公开 `AxisControl`、`IoControl` 属性，替换对应页面占位模板；已有构造器调用保持兼容。
- `MainViewModel.ShutdownMotionAsync()` 返回会话关闭任务。现有同步 `Dispose()` 继续解除 UI 订阅，控制器通过异步关闭流程释放。
- MainWindow 关闭先检查 `CanLeaveSession()`；允许离开后暂缓关闭，await `ShutdownMotionAsync()`，完成后以守卫避免重复关闭。事件签名必须异步时捕获并记录异常。
- 重新登录先等待运控释放再创建登录窗口；同一次关闭/重登仅执行一套释放。释放异常仍可报告并完成关闭，不能卡住退出或跳过日志。
- 页面 code-behind 仅 InitializeComponent；所有操作、输入和状态通过绑定。连接区的仿真标识明确，状态反馈区位置固定。

- [ ] 按已确认设计创建两个页面及中英文资源，复用主题、管理按钮和输入框风格，补充键盘与辅助功能标签。
- [ ] 测试导航绑定、初始未连接、页面权限过滤、主窗口关闭/重登等待释放及权限草稿拦截。
- [ ] 使用 WPF 仿真预览检查暗/亮主题、中英文、窗口缩小、零轴/零 IO、错误/忙碌/急停状态；记录实际验证，不操作真实设备。
- [ ] 运行：`dotnet test Tests/Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~MotionControlPageTests|FullyQualifiedName~MainViewModelTests|FullyQualifiedName~AuthorizationTests"`。

## 任务 5：扩展说明与交付验证

**文件**

- 更新 `Motion/README.md`、`DESIGN.md`、`UX-CONTRACT.md`，描述实际接口、页面行为、仿真范围和厂商子类接入步骤。

- [ ] 写明厂商子类的核心方法、轴/IO 标识映射、SDK 错误转换、紧急操作可中断要求、状态回读和句柄释放；不提供无法验证的厂商实现。
- [ ] 复查初始化顺序、权限检查、异常处理、订阅解除及 UI 线程更新；复核所有新增 ViewModel 分区及中文注释。
- [ ] 串行执行：`dotnet test Tests/Tests.csproj -c Release --no-restore --verbosity quiet`，随后 `dotnet build AutomationControlSystem.slnx -c Release --no-restore --verbosity quiet`。
- [ ] 执行代码复查，处理本轮缺陷，最终报告测试结果、实际页面验证和真实硬件未验证的限制。

## 建议执行方式

建议由当前代理在本会话内依次实现，完成后进行独立代码复查。五项任务共享控制器、快照和关闭流程，顺序实现便于保持接口一致，也可避免多个代理修改同一文件。用户选择该方式后使用 executing-plans 技能执行。

## 实际交付记录（2026-10-01）

五项实现已完成；完整解决方案 Release 构建 0 警告/错误，167 项测试通过。仿真离屏预览检查了深浅主题、中英文、缩小窗口、未连接、空轴/IO 和急停显示；忙碌、异常、权限与取消由自动化测试覆盖。关闭/重登的窗口事件保护经过静态复查，未进行完整人工登录退出流程，也未执行真实硬件操作。独立复查发现的三项状态/释放/关闭问题已修复并再次复查通过。

用户追加 Tool 布局要求已完成：左侧菜单、右侧容器、底左版本和底右时间，默认/最小尺寸预览和时钟通知、草稿保留验证通过。
