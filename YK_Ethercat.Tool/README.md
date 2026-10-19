# YK_Ethercat.Tool

独立 WPF 优易控指令测试程序，位于解决方案的 **6. Tool** 分组。直接依赖 `Hardware`，调用链为 `YK_Ethercat.Tool → YkDiagnosticSession → HardwareManager（ControllerId）→ IHardwareController → YkEthercatHardware → YK_Ethercat → 官方 SDK`；UI 复用 `Common.Mvvm` 和 `WpfControlLibrary`，不引用 Motion、Main 或现有 Tool。

## 启动

在 Visual Studio 中将本项目设为启动项目，或执行：

```powershell
dotnet run --project YK_Ethercat.Tool/YK_Ethercat.Tool.csproj
```

使用 .NET 10 WPF。优易控 SDK 默认目录为 `D:\YouKong\ProCon`，可先执行 `./YK_Ethercat/Copy-YouKongDependencies.ps1` 收集依赖，构建/发布自动复制到本工具目录；未收集时沿用底层 `YouKongSdkDirectory`，位数由 `YouKongNativeArchitecture` 决定。Runtime 和驱动需按厂商要求安装。程序启动保持离线，不自动连接或执行命令。

## 页面与功能

主窗口采用左侧菜单、右侧页面容器，底栏显示版本、连接状态、操作反馈及当前时间。菜单仅保留“系统”和“轴控制”。DiagnosticCommandView 与 DiagnosticLogView 及后台文件已删除，轴/IO/PDO/SDO 指令菜单、全局搜索、JSON 参数编辑、参数模板、日志显示、清除和导出功能一并移除；右侧不再保留日志栏或分隔条，页面容器使用全部剩余宽度。

Views 目录仅存放页面及后台代码；Selectors/DiagnosticPageTemplateSelector.cs 按菜单 PageTemplateKey 选择系统页或轴控制页。切换菜单不创建控制器，不自动下发设备指令；忙碌或待确认时冻结菜单。

### 系统

SystemView 绑定 SystemViewModel，提供连接控制器、断开控制器、冷复位和热复位。连接一次建立本机控制器及 Runtime 通道；断开前由硬件层确认本工具启动的运动已停止，再释放资源。仅支持本机共享内存句柄 0。

冷复位默认服务重启间隔 1000ms，重启实时系统和 Runtime；成功后立即禁止普通设备指令，保留待释放资源，等待服务恢复后手动断开并重新连接。热复位默认主站 A（含其他节点），停止轴并关闭输出。复位先显示实际指令及参数，取消或 Escape 不下发，确认后才经 Hardware 路由执行；返回成功仅表示 SDK 接受，完成情况需回读确认，不自动重试或重连。

### 轴控制

AxisView.xaml（后台 AxisView.xaml.cs）在根节点通过 MainWindow.DataContext.AxisPage 绑定 AxisViewModel；主窗口模板只创建页面，不重复设置 DataContext。d:DesignInstance 声明设计期类型且不实例化 ViewModel；当前自定义页面布局保持，后续控件可直接绑定已有属性和命令。AxisViewModel，支持轴号校验、手动读取实际位置与基本状态、使能、去使能、清除报警和停止。轴号范围由所选控制器 AxisCapacity 决定，不读取 Main 的轴配置。位置和 SDK 状态为上次读取的快照，切换轴号、断开或冷复位后清空；页面打开和切换不自动读取硬件。

使能和清报警使用共享确认流程，确认期间固定轴号，取消不下发；去使能与停止按既有规则直接执行。忙碌时禁止普通操作，停止仍可提交，SDK 调用遵循原有串行边界。停止指令返回不代表轴已经停止，需读取状态确认。

## 操作反馈与退出

操作返回和失败提示直接显示在底栏，长消息悬停可查看完整文本，轴读取结果显示在轴控制页。窗口不维护操作日志列表，不提供日志清除或导出。

主窗口统一跟踪活动任务，退出先等待设备调用实际返回，再释放会话并停止时钟。停止或释放失败时保留资源和窗口以供重试。自动验证使用模拟接口与离线 WPF 窗口，不连接真实设备；本工具不应用 Main 的权限或业务互锁，也不改写 Main 的参数、配方或数据库。

## 控制器路由

Tool → YkDiagnosticSession → HardwareManager（ControllerId）→ IHardwareController → YkEthercatHardware → YK_Ethercat → 厂商 SDK。Tool 不创建 SDK 对象，底层 YK_Ethercat 不反向引用 Hardware。未知 ControllerId 明确拒绝，不回退到其他控制器；会话只释放指定控制器，释放失败保留注册供重试。底层指令元数据仍用于专用页面固定操作的参数校验与确认，通用指令测试界面已移除。

## 优易控工具轴运动

`YK_Ethercat.Tool` 的轴控制页可读取 Runtime 实际使用的全部轴号并通过下拉框选择，提供位置/状态回读、使能、去使能、清报警、停止、回零、相对运动、绝对运动和正/负向速度运动。回零先读取所选轴现有回零配置，相对/绝对运动沿用控制器已有运动曲线；速度输入必须为大于零的有限数值。运动请求固定轴号和参数后进入页内确认，可取消，未确认不下发运动。停止入口固定显示；断开连接后清空已读取列表及选择，需重新读取。所有指令经过 Hardware 会话路由，页面不直接调用厂商 SDK，不自动连接或启动运动。

验证：模拟会话覆盖稀疏/空/异常轴列表、参数校验、确认/取消、回零读取失败和停止路由，WPF 测试覆盖 980×720、1280×820 的绑定与确认焦点；未连接真实设备验证。

轴控制顶部改为三列对齐布局：读取所有轴、轴号下拉框和只读当前位置显示框等高排列；停止轴移到下一行，与读取状态、使能等按钮并列，顶部工具栏仍固定显示。

工业主题下拉框的展开列表与选择框本身等宽，轴号等短选项不再造成弹出列表过窄；保留原有滚动和选中行为。

选择轴号后自动顺序读取该轴的理论位置（规划位置）、实际位置和基本状态；读取全部轴后，默认选中的第一个轴也自动读取。固定顶部显示两种位置及使能、原点信号、正限位、负限位、轴报警和驱动器报警，报警代码可通过悬停查看。页面显示期间每轮读取完成后间隔 500ms 自动更新，已移除手动读取位置/状态按钮。原点信号不等同于回零完成，轴/驱动器报警分别依据 `warnning` 的位 0/位 1；未提供或读取失败显示未知，断开和切换目标时清除旧快照。所有读取通过共享 Hardware 会话，保持串行和任务跟踪；切页、断开、执行指令、待确认及退出时暂停轮询，读取不会重叠，关闭等待活动读取结束。自动读取成功不覆盖底栏的操作反馈，失败显示错误并清除旧快照。
