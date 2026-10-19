# YK_Ethercat.Tool

独立 WPF 优易控指令测试程序，位于解决方案的 **6. Tool** 分组。直接依赖 `Hardware`，调用链为 `YK_Ethercat.Tool → YkDiagnosticSession → HardwareManager（ControllerId）→ IHardwareController → YkEthercatHardware → YK_Ethercat → 官方 SDK`；UI 复用 `Common.Mvvm` 和 `WpfControlLibrary`，不引用 Motion、Main 或现有 Tool。

## 启动

在 Visual Studio 中将本项目设为启动项目，或执行：

```powershell
dotnet run --project YK_Ethercat.Tool/YK_Ethercat.Tool.csproj
```

使用 .NET 10 WPF。优易控 SDK 默认目录为 `D:\YouKong\ProCon`，沿用底层 `YouKongSdkDirectory` 与 `YouKongNativeArchitecture` 构建属性；Runtime 和驱动需按厂商要求安装。程序启动保持离线，不自动连接或执行命令。

## 使用

主页面为 `Views/MainWindow.xaml`，后台文件为 `Views/MainWindow.cs`，由 `MainWindowViewModel` 管理菜单、共享会话、日志和退出生命周期。系统页面为 `Views/SystemView.xaml`、`Views/SystemView.cs`，绑定专属 `SystemViewModel`（MainWindowViewModel.SystemPage），管理本机连接/断开、通道打开/释放、版本与线程 ID 查询。系统页操作复用主窗口的任务跟踪和日志入口；切页保留同一个系统视图模型及输入，关闭仍等待系统页活动任务完成。

主窗口采用左侧菜单、中间绑定 `CurrentPage` 的 ContentControl 页面容器、右侧统一日志栏：左侧宽 180px，提供“系统、轴指令、IO 指令、系统指令、PDO 指令、SDO 指令”。首次显示系统页；所有页面共享同一个连接、结果及日志，切换菜单不创建额外会话或下发指令。页面标题、连接状态和停止轴操作所在的整行顶栏已移除，页面容器和统一日志区向上扩展；底栏依次显示版本、连接状态、操作反馈和时间。

菜单通过 `PageTemplateKey` 指定页面模板，`DiagnosticPageTemplateSelector` 将当前页面填入容器；容器不再默认固定显示指令页。运行时默认打开系统页，无页面数据时保持空容器。新增页面时，在 MainWindow 资源中注册 DataTemplate，并在菜单项设置对应的 PageTemplateKey，即可接入切换；各页面可使用自己的模板内容，现有系统页与指令页继续共享主窗口会话。忙碌和待确认期间的菜单冻结规则保持。

1. 在“系统”首页点击“连接本机控制器”（AttachLocalController），再点击“打开通讯通道”（OpenRuntimeChannel / YKM_SysLoadLib）打开与 Runtime(ProR) 的通道。仅支持本机共享内存句柄 0；本机连接阶段不验证 Runtime 是否可用，打开通道后才能执行设备指令。底层 ConnectLocal 保留一体连接流程。
   - “获取库版本”查询 YKCAT2 库，可在通道打开前执行；“获取 Runtime 版本”和“获取线程 ID”在通道打开后调用对应 SDK 接口，线程 ID 为 YKM_GetThreadID 原始返回值。版本同时显示原始十进制/十六进制值，不推测版本位段。
   - “释放系统资源”（YKM_SysUnloadLib）关闭 Runtime 通道，保留控制器连接以便重新打开；“断开控制器”释放本机通道并清除连接状态。本机资源释放失败时保留资源所有权，允许重试；首页显示实际返回、失败详情及日志。
2. 从左侧菜单进入指令页，在页内下拉框选择对应类别的方法。搜索非空时跨分类匹配方法名和参数类型，保留搜索词切换菜单仍为全局搜索；清空后恢复所选菜单类别。仍匹配的已选指令保留参数草稿，进入系统页再返回原分类也保留草稿。
3. 编辑右侧 JSON 参数。“参数类型与枚举值”展示完整字段类型和枚举名称；枚举可使用名称或已定义整数，所有整数地址/索引使用十进制。模板只提供结构，不自动填写现场运动参数。
4. 点击“执行指令”。读取直接执行，运动、输出及参数写入先显示待确认请求；核对后点击“确认执行”，或取消/Escape。确认期间固定方法和参数快照，冻结菜单与编辑，默认焦点为取消。去使能、停止及设置软件急停可直接执行。
5. 返回区显示实际 SDK 返回结构或异常；调用成功仅表示 SDK 接受，运动完成需读取轴状态。SDO BeginRead/BeginWrite 返回队列索引，需手动使用同一连接的 ReadStatus 查询，valid 为 TRUE 才可使用数据。
6. 停止操作可通过“轴指令”中的 Axis.StopAxis 执行，按模板填写实际轴号与停止方式。同步 SDK 调用仍串行，不能被强行中断。

当前目录覆盖现有五类封装的 **77 个方法**，不开放任意 P/Invoke 或脚本调用。JSON 必须提供全部参数及结构体字段；未知、重复、缺失字段、非法类型/枚举和不符合 SDK 内嵌定长数组布局的参数会在下发前拒绝。上层使用原封装的地址、速度及 SDK 返回码校验。

IO 测试使用 SDK 的 **全局 byteIndex / bitOffset**，不读取 Main 的 IO 文件，也不把 I0001 等配置编号当作全局字节。PDO 数组元素为 16 位字；SDO byteCount 为 1～4；字节序及地址均沿用厂商定义。

## 日志与退出

主窗口右侧的 DiagnosticLogView 常驻显示最近 500 条请求/返回/错误，显示请求时间、指令和参数；系统页和各分类页不再重复放置日志。切换菜单保持同一份日志，可拖动分隔条调整日志栏宽度；长行自动换行，日志独立滚动，空日志时显示提示并禁用清除/导出。

“清除日志”只清空当前窗口；“导出日志”通过保存文件对话框选择位置，保存选择路径后当前显示内容的 UTF-8 文本快照，不读取 Main 或系统历史日志，不自动落盘。取消选择不导出，失败在窗口显示错误。最小窗口保持 980×720，窄页面中的请求与返回上下排列，编辑区域独立滚动，确认按钮保持可见。

释放系统资源、断开或关闭前等待已启动任务（含导出）结束；向本工具本次连接发起过运动的轴发送停止并有界回读确认，再释放连接，不干预其他程序启动的轴。停止失败或状态不能确认时保留连接及窗口，显示失败详情供再次停止或重试关闭。连接状态显示使用无锁快照，避免 SDK 阻塞时卡住 UI；不自动重试指令或恢复连接。

本工具直接测试真实控制器，不应用 Main 的用户权限或业务互锁，不改写 Main 的参数、配方或数据库。自动验证仅使用模拟 SDK/会话与离线 WPF 窗口，尚未进行真机测试。

## 控制器路由边界

Tool 只使用 Hardware 的会话、指令元数据和结果，不创建 SDK 对象，也不直接依赖优易控适配器。IHardwareController 由 Hardware 定义，YkEthercatHardware 复用现有优易控封装实现该接口；底层 YK_Ethercat 不引用 Hardware。默认会话在 Hardware 内注册本机优易控控制器；通过 YkDiagnosticSession(manager, controllerId) 可选择管理器中已注册的控制器，连接、执行、停止和释放均按该标识分发。未知标识明确拒绝，不回退到其他控制器。指令目录与停止轴范围由所选控制器提供，菜单、参数确认、日志及关闭等待流程沿用现有行为。
