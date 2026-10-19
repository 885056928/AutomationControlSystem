# DESIGN.md

## Product context
- Product: 设备控制系统
- Surface register: Product / internal operations
- Primary job: authenticate an operator and enter the control surface
- Language: Simplified Chinese

## North Star
工业灰、克制、可靠。界面像控制柜面板，而不是消费级应用：石墨灰分层、冷白文字、低饱和边框，并以设备状态黄作为唯一强调色。

## Palette
- `canvas`: `#15191C` — application background
- `surface`: `#20262A` — primary panels and cards
- `surfaceRaised`: `#293036` — input and elevated control surfaces
- `border`: `#3B454C` — separators and control outlines
- `textPrimary`: `#E9EDF0` — headings and primary values
- `textSecondary`: `#9CA8B0` — labels, hints, and supporting copy
- `accent`: `#D7A33D` — primary action and status emphasis
- `danger`: `#E06A64` — validation and failure state
- `success`: `#62B58C` — online/success state

## Typography
- Display: Segoe UI Semibold
- Body: Segoe UI
- Utility/data: Consolas
- Chinese fallback: Microsoft YaHei UI

## Layout
- Login: two-column shell with a brand/status column and a focused credential panel.
- Main: fixed operational header, restrained status band, and an open workspace.
- Keep actions vertically aligned, avoid decorative cards, and maintain stable reserved space for validation and busy states.

## Shapes and elevation
- Radius: 4px for controls, 8px for panels.
- Elevation: use border and surface contrast; avoid heavy shadows.
- Signature: a narrow amber control strip paired with compact equipment-status indicators.

## Motion
- 120–160ms ease-out for focus and hover transitions.
- No ambient or looping animation.

## Accessibility and interaction
- Every input has a visible label and keyboard focus treatment.
- Primary action is invoked with Enter; failures render inline rather than in native dialogs.
- Text and focus indicators meet WCAG AA contrast targets.
- Error text is announced through the view's accessible description and is not conveyed by color alone.

## Runtime mapping
- WPF resources: `WpfControlLibrary/Themes/IndustrialTheme.xaml`
- Login window: `Main/Views/LoginView.xaml`
- Main window: `Main/Views/MainWindow.xaml`
- 特殊控件统一来源：`WpfControlLibrary`
- 密码输入控件：`WpfControlLibrary.Controls.Passwork`
- 多语言资源：`Language/Resources/Strings.zh-CN.xaml`、`Language/Resources/Strings.en-US.xaml`
- 主题资源：`Main/Resources/IndustrialTheme.xaml`、`WpfControlLibrary/Themes/IndustrialLightTheme.xaml`
- 用户数据库：`%LocalAppData%/AutomationControlSystem/Data/automation-control.db`（SQLite）
- 密码存储：PBKDF2 + 随机盐，不保存明文；取消首次登录改密，密码由上级管理；开发者密码仅 Tool 可修改，不再记录失败次数或锁定账号
- 配置文件：`Config/App/SystemConfig`
- 日志框架：Serilog
- 日志目录：可配置并支持本地选择，默认 Logs/yyyyMMdd，每天 00:00 自动创建五类日志文件
- 日志分类：操作日志、报警日志、调试日志、通讯日志、流程日志
- 日志保留：可配置保存天数，超期目录自动删除
- 日志容量：可配置总容量上限，超限时删除最早日志
- 日志格式：完整时间、当前用户、日志内容
- 日志查看：按尾部读取最近记录，限制内存占用
- 公共项目：Common（模型、数据、服务、MVVM 基础）
- 硬件项目：Hardware（串口、TCP 网口、运动控制卡等底层连接）
- 运动控制项目：Motion（控制器抽象、运动命令和仿真运控）
- 运行时数据项目：RunTimeData（运控与界面交互的数据快照和通知）
- 基础参数项目：BasicConfig（设备参数模型、默认值、加载和保存）
- 配方参数项目：RecipeConfig（配方、配方参数、激活配方和持久化）
- 工具项目：Tool（独立 WPF SQLite 数据查看与维护入口）
- 页面项目：Pages（容器页面和页面 ViewModel）
- 窗口项目：Windows（非核心窗口、弹窗和工具窗口）
- 启动项目：Main（核心窗口、启动参数、配置和窗口协调）
- Behavior contract: `UX-CONTRACT.md`
- 权限页面：`Pages/Views/PermissionManagementView.xaml`，沿用工业灰主题、左侧角色列表和右侧功能列表；琥珀边框用于待确认的权限变更。
- 管理操作按钮：`Pages/Resources/ManagementStyles.xaml`，颜色取主题动态资源，提供键盘焦点与禁用状态。
- 权限业务规则：`docs/permissions.md`；运行时权限目录：`Common/Security/PermissionCatalog.cs`。
- 重复启动提示：`Main/Views/StartupErrorWindow.xaml`，使用既有工业主题和主操作按钮；提示文案按需求固定为中文。
- 参数窗口统一使用左侧 220px 菜单、16px 间距、右侧内容容器。设备参数仅包含“设备信息”页，配方参数仅包含“配方信息”页；共享样式位于 `WpfControlLibrary/Themes/ParameterWindow.xaml`，使用 Main 的动态主题资源。
- 主界面右栏宽度 240px：当前配方下拉框及追溯编号 → 特殊功能标题 → 整机复位、开始、单步、清除报警、停止供料、设备参数、配方参数，按钮单列排列；不再显示设备状态、连接状态和当前操作员。

- 参数编辑窗口不显示系统标题栏按钮，顶栏可拖动；底部固定取消/保存。编辑框复用 `ParameterEditorStyle`，采用主题动态颜色与琥珀键盘焦点边框。

- 系统设置 → 路径管理：四个纵向路径输入框与浏览按钮，底部固定取消/保存和状态反馈，复用 ParameterEditorStyle 与 ManagementActionButtonStyle。日志页仅编辑保留天数/容量，不再编辑日志目录。

- Tool 主界面：沿用 ToolTheme 工业主题，左侧 180px 功能菜单、12px 间距、右侧内容容器；30px 底栏左侧版本、中间操作反馈、右侧时间。数据库工具栏随内容宽度换行，表格按 200 条分页；字段编辑在右侧独立容器，保存/取消固定显示，删除采用页内确认。

- 轴控制与 IO 控制复用 ManagementStyles / ParameterWindow 的动态主题：页面直接显示轴筛选、状态总览与参数/操作区或 DI/DO 两列容器，底部固定结果反馈；移除顶部控制卡连接面板。

- Tool 左侧菜单由程序目录 Config/App/AppMenuConfig.json（JSON）生成；Title 显示、Name 稳定路由、IsVisible 过滤、Remark 提示。配置顺序与标题不参与页面路由。

- Main / Tool 菜单使用共同的数据模型、JSON 服务及 WpfControlLibrary/Themes/AppMenu.xaml 模板；规范详见 docs/app-menu-config.md。主菜单字号 13/10、项 padding 12,10、圆角 4、选中与键盘焦点为琥珀左侧指示线；Main 二级菜单仅调整横向间距。

- Tool → 菜单配置：沿用工业主题，顶部明确目标文件，左侧 280px 两级菜单树，右侧可滚动属性编辑及分组调整；底部固定保存/取消。保留 Main 的语言资源键并展示中文标题；保存仅写入已加载文件，根据文件内容匹配 Main 两级或 Tool 单级菜单，保存写回已加载文件。

- Tool → IO配置：复用 ToolTheme，顶部方向与配置文件路径，左侧只读点位表格，右侧 280px 草稿编辑器；保存/取消固定在编辑区底部，删除采用页内确认，路径和操作反馈保持可见。

- Tool → IO配置：搜索区位于列表操作按钮下方，复用 ToolTheme 的输入框与按钮，固定展示匹配数量；使用明确的搜索标签、字段提示和无匹配反馈。

- IoControlView 沿用左右 DI/DO 容器，输入/输出使用只读 DataGrid 表格；编号、状态和输出操作列靠前，配置字段横向滚动查看，长列表使用行/列虚拟化。选中单元格保持深色主题，状态区分 ON/OFF、未确认、未匹配、未启用。

- IO 点位状态使用 16px 指示灯和文字双重表达，ON 为绿色、OFF 为深灰；输出表格操作列提供独立切换按钮，复用运控按钮样式与键盘焦点。

- Tool → 轴配置：复用 IO 配置页的工业主题、搜索工具栏、左侧表格与右侧 280px 草稿编辑区，保存/取消固定底部；两页共用默认设备配置路径定位和深色选中单元格样式。

- Tool 的 IO配置与轴配置通过“选择文件”打开已有 JSON，选中后直接加载，保存和删除写入该完整路径（支持自定义文件名）。标准 InputConfig.json / OutputConfig.json 自动匹配输入/输出方向，自定义 IO 文件沿用所选方向；选错配置类型时提示错误且不写文件。取消文件选择保持当前内容，编辑取消及外部文件变更保护保持不变。

- 轴控制页采用左右结构：左侧从上到下为群组与全局搜索、轴选择、只读速度参数；右侧从上到下为所选轴状态、运动操作、当前窗口日志。左侧轴列表保留圆角、选中红框及浅绿/浅红/浅灰状态配色，点击后显示对应轴。搜索仍跨群组匹配编号、名称、描述、分组或类型，清空后恢复所选群组；筛选隐藏当前轴时清空操作目标。 右上显示当前位置、使能、正限位、负限位、原点信号、回零完成、运动及报警状态。运行状态仅按配置轴名称与控制卡 AxisId 唯一匹配；未匹配、未连接或状态未确认时显示未知并禁止普通运动。限位和原点信号允许未提供，未提供不显示为 OFF；原点传感器与回零完成是不同状态。 速度参数仍按回原、相对、绝对、速度运动和 Jog 分组只读显示，浏览不创建或改写文件。中部提供使能、去使能、相对/绝对运动、正向/负向速度运动、回零及停止；回零沿用控制器设置，运动使用操作区输入速度，不自动下发整组参数。速度运动由 Motion 公共入口下发，既有驱动未实现时明确返回不支持；仿真只返回运行/停止状态，不虚构连续位置变化。 窗口日志逐次记录请求时间、操作编号、轴、输入参数，以及实际成功/失败返回、异常或取消。切换所选轴不改变已发操作的日志归属。清除只清空此窗口列表，导出通过保存文件对话框选择位置，以 UTF-8 文本保存选择路径后当前显示列表的快照，不读取系统历史日志，也不追加之后产生的记录。导出失败保留窗口日志并显示错误。页面切换沿用本次 Main 会话的日志，重新启动不恢复；原有系统日志机制不变。

- Tool 速度配置沿用 ToolTheme：顶部轴清单文件及轴名称选择，左侧参数组菜单，右侧可滚动字段，底部固定保存/取消及文件反馈；共享七项运动曲线定义，深色输入框与工业主题下拉框保持一致。

- 轴控制和 IO 控制移除顶部连接/仿真/急停面板，主内容上移并填充可用区域；后台权限、连接和状态确认门槛不变。

- IO 控制顶部增加主题一致的群组下拉框、搜索输入框和清空按钮，窄窗口自动换行，匹配数量与跨群组搜索提示固定在工具栏；不恢复已删除的连接面板。

- 轴状态卡片资源统一定义在 `Pages/Views/AxisControlView.xaml`：左栏宽 300，轴项随列表宽度拉伸、高 82、圆角 8、内边距 12、纵向间距 8；未使能/未知 `#E2E5E8`，使能 `#DDF1E2`，报警 `#F7DADA`，文字 `#25313A`，选中边框 `#D32F2F`。右侧状态与操作可滚动，日志固定在底部区域；状态灯同时使用文字表示，键盘焦点可见。

- Tool 轴配置与 IO 配置复用既有表格列和右侧草稿输入样式增加 ControllerId 控制器标识，空值表示未指定；列标题、可定位标签及输入框均使用“控制器标识”，搜索范围包含此字段。

- Main 首次显示后初始化所需控制器，底部版本号与时钟之间显示本地化连接进度或结果；中间列占剩余宽度，长消息省略并提供完整悬停提示，避免挤压时钟。沿用主题文本色及读屏状态通知，不恢复已移除的连接面板。

- `YK_Ethercat.Tool/Views/MainWindow.xaml` 为独立工程测试台：复用 WpfControlLibrary 的 IndustrialTheme、ParameterWindow、AppMenu 资源，沿用石墨灰、琥珀指示线、圆角与键盘焦点。左侧 180px 功能菜单包含系统、轴控制、轴指令、IO 指令、PDO 指令及 SDO 指令；已删除系统指令分类和对应搜索项，中间 ContentControl 绑定 CurrentPage，由 DiagnosticPageTemplateSelector 按菜单 PageTemplateKey 填充系统首页、分类指令页或后续注册的其他页面模板，无数据时保持空容器；指令选择、全局搜索、JSON 参数、类型说明、原始返回位于中间页面，统一有界日志视图 DiagnosticLogView 常驻主窗口最右侧，默认宽 300px、最小宽 240px，可通过分隔条调整。首个“系统”页 SystemView 使用上下排列的圆角连接与复位面板，分别提供“连接控制器”“断开控制器”和“冷复位”“热复位”；复位说明明确 1000ms 冷复位间隔及主站 A 热复位范围，复用主窗口确认状态与命令，在下方显示确认区，默认焦点为取消，支持 Escape，不连接或忙碌时禁用复位，绑定 MainWindowViewModel.SystemPage（SystemViewModel）；连接一次建立本机 Runtime 通道，共享会话、日志及活动任务归主窗口统一拥有，操作结果进入右侧统一日志，连接状态继续显示于底栏；删除原页面标题、连接状态与独立停止轴所在的顶栏，页面容器及日志区向上扩展；底栏依次显示版本/连接状态/反馈/时间，连接状态保留文本、主题颜色与完整提示。菜单禁用时保持深色背景，JSON 使用 MonoFont；公共样式集中于 YK_Ethercat.Tool/Resources/DiagnosticStyles.xaml。最小窗口 980×720，内容宽度不足 560px 时请求与返回上下排列，编辑区提供最小可读高度及独立滚动，清除/导出按钮常驻日志栏顶部，日志空状态使用文字提示；两个编辑容器及日志各自滚动，不改变既有 Tool 页面。

- 优易控工具 AxisView 使用既有主题与圆角面板，顶部并列轴号输入和上次读取位置，下方为读取位置/状态、使能/去使能/清报警/停止操作及只读 SDK 状态。按钮在窄页面自动换行，页面整体滚动；待确认区域位于底部，默认聚焦取消并滚入可视区。位置与状态明确标记为读取快照，轴号变更或连接失效后清空；AxisViewModel 保存在主窗口，切换菜单不重新连接或丢失目标轴。日志继续由主窗口右侧统一显示。
