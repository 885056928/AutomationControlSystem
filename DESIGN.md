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
- 密码存储：PBKDF2 + 随机盐，不保存明文；初始账号首次登录强制改密，连续失败 5 次锁定 5 分钟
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
- 工具项目：Tool（独立 WPF 参数测试与维护入口）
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
