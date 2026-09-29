# UX-CONTRACT.md

## Scope
Login and application entry only.

## Canonical states
- Idle: username and password are editable; primary action is available.
- Invalid: generic inline error appears; username is preserved; password is cleared.
- Success: login view closes after the main window is shown.
- Window close before success: the application exits.

## Validation and feedback
- Empty username or password: `请输入用户名和密码。`
- Invalid credentials: `用户名或密码不正确。`
- Never use native alert/confirm dialogs.
- Errors use inline text and do not replace the user's username.

## Navigation
- Startup destination: `Main/Views/LoginView.xaml`.
- Success destination: `Main/Views/MainWindow.xaml`.
- Login ViewModel never references WPF windows; the view translates a successful authentication event into navigation.

## Main 单实例启动

- Main 使用固定名称的 Windows 全局互斥量，同一台电脑仅允许运行一个 Main 实例；独立 Tool 不受此规则影响。
- 在日志、配置、数据库和登录窗口初始化之前检查。重复启动显示应用内错误窗口，提示原文：`程序已打开,请勿重复启动`。
- 确定、Enter、Escape 或关闭提示窗均退出重复实例，退出码为 1，不影响原实例。
- 正常退出释放互斥量句柄；异常终止由操作系统回收，下次可正常启动。拒绝的实例不持有互斥量句柄。
- 验证：`SingleInstanceGuardTests` 覆盖重复启动、并发启动和跨进程异常退出恢复。

## Accessibility
- Visible labels for both inputs.
- Logical tab order and visible focus.
- Enter invokes the login action.
- Validation message is exposed to accessibility APIs where supported.

## Theme ownership
- Visual tokens and rationale: `DESIGN.md`.
- Runtime resource dictionary: `WpfControlLibrary/Themes/IndustrialTheme.xaml`.


## 特殊控件所有权
- 密码输入：UI:Passwork。
- 密码显示/隐藏由控件内部维护。
- 登录页不得直接使用原生 PasswordBox。

## 语言与本地化
- 默认语言：zh-CN。
- 支持语言：zh-CN、en-US。
- 登录页和主界面提供语言切换。
- 页面文本使用动态资源，切换后立即更新。
- 语言资源统一存放在 Language 项目。

## 主界面壳层
- 主界面初始状态为最大化。
- 顶部栏包含图标、标题、登录状态、语言切换、主题切换和窗口控制按钮。
- 中间区域用于业务工作区。
- 底部状态栏显示软件版本和当前时间，时间每秒刷新。
- 支持暗色和亮色两套工业主题。

## 用户与数据库
- 用户数据存储在本地 SQLite 数据库。
- 初始用户：开发者（developer）、管理员（admin）、工程师（engineer）、操作员（operator）。升级与账号同名处理见 `docs/permissions.md`。
- 初始密码统一为 123456，数据库中仅保存加盐哈希。
- 登录页通过用户选择框选择启用用户，再输入密码登录。
- 用户管理页面支持新增、修改、启用/禁用和删除用户。
- 当前登录用户不能删除自己，至少保留一个启用的开发者；角色管理边界见 `docs/permissions.md`。

## 重新登录
- 主界面顶部提供重新登录按钮。
- 点击后先显示新的登录页，再关闭当前主窗口。
- 重新登录复用同一 SQLite 用户服务。

## 软件配置
- 配置文件：Config/App/SystemConfig。
- 存储当前语言、主题、软件版本和设备代码。
- 启动时读取并应用语言和主题。
- 用户切换语言或主题后自动回写配置。

## 主界面导航
- 中间区域由一级菜单、页面容器、二级菜单和右侧功能区组成。
- 点击一级菜单后，底部二级菜单切换到对应的菜单集合。
- 一级菜单切换时默认选中新的第一个二级菜单。
- 点击二级菜单后，中间页面容器显示对应页面。

## 项目分层
- `Common`：公共模型、SQLite 数据层、服务和 MVVM 基础。
- `Pages`：容器页面和页面 ViewModel。
- `Windows`：窗口界面和窗口 ViewModel。
- `Main`：程序启动、启动参数、配置加载和窗口协调。
- 依赖方向必须保持为 `Common → Pages/Windows → Main`，下层不得反向引用 Main。

## 权限管控与公共控件

业务来源：`docs/permissions.md`，根据用户于 2026-09-28 确认的角色层级执行。

| Capability | Canonical owner | Source of truth | Allowed variants | Verification |
|---|---|---|---|---|
| Select/Listbox | WPF ListBox / IndustrialComboBoxStyle | DESIGN.md；docs/permissions.md | 原生角色列表；既有工业主题角色下拉 | PermissionManagementTests；渲染检查 |
| Form | PermissionManagementViewModel / UserManagementViewModel | docs/permissions.md | 用户编辑；角色功能勾选 | AuthorizationTests；PermissionManagementTests |
| Scrollbar | WPF ScrollViewer 原生滚动条 | DESIGN.md | 权限列表内部滚动；底部操作常驻 | 小尺寸渲染检查 |
| Toast | 页面内 StatusMessage 文本 | UX-CONTRACT.md | 成功、失败、未保存、冲突；权限页启用 LiveSetting | PermissionManagementTests |
| CRUD | UserService + UserRepository | docs/permissions.md | 用户增删改；角色权限事务保存 | UserServiceTests；AuthorizationTests |

- 权限页复用 Main 的动态主题与 Language 中英文资源，不增加独立色板。
- 角色数量固定且最多三个，使用全部呈现的 ListBox；功能目录固定，内部滚动，不引入分页。
- 工程师、操作员不显示用户管理和权限管控入口；管理员和开发者只看到各自可管理的角色与用户。
- 保存权限先显示页面内确认区，取消不丢失勾选；角色切换保留草稿，退出被草稿保护拦截时定位权限页。
- 被撤销的页面从菜单移除；按钮禁用与服务层检查共同生效。
- 本项目为 Windows WPF。浏览器 URL、HTML 表单、CSS 滚动条规则不适用；采用 WPF 原生键盘、滚动条和辅助功能机制。

## 参数窗口导航

- 设备参数与配方参数窗口使用相同尺寸、左侧菜单和右侧 ContentControl 容器；每个窗口仅有一个默认选中的信息页。
- 设备参数仅保留“设备信息”，展示配置中的设备编号和工位名称；移除原分类导航与参数表页面。
- 配方参数仅保留“配方信息”，页内下拉选择配方，展示名称、代码、版本、说明和启用状态；移除原配方导航与参数表页面。
- 两个窗口无系统最大化、最小化和关闭按钮，顶部可拖动；底部固定“取消”和“保存”。Escape / Alt+F4 退出均不保存。
- 输入为窗口独立草稿；配方切换保留本窗口中各配方的草稿，但不改变激活配方。保存统一提交本窗口所有修改，成功后关闭；取消直接丢弃草稿并关闭，再打开重读本地已保存值。
- 保存前重新检查功能权限，设备编号/工位名称及配方名称/代码/版本不能为空。保存失败保留草稿与窗口，并显示可重试提示。
- 本地 JSON 先写入同目录临时文件再替换，成功后发布 RunTimeData 不可变快照；失败时文件和运行数据保持原值。启动时重建运行数据快照。
- 移除窗口刷新按钮，避免编辑途中意外覆盖草稿；已有配置及未展示的参数均保留。空配方列表禁止保存。
- 内容区可垂直滚动，不挤压菜单和底部状态栏；窗口跟随主程序深浅主题和中英文语言资源。
- 主界面右侧的配方名称、批次编号、晶圆编号、编带编号等信息位于启动按钮上方。

## 主界面配方选择与功能栏

- 当前配方下拉框在主界面直接激活配方；成功写入本地后更新 RunTimeData，重新启动保留选择。与配方参数窗口中仅选择编辑对象的下拉框区分。
- 切换失败回退到已生效的选择并显示原因；空列表不可切换，禁用配方可见但不可选择，实际提交时重新检查配方与权限。
- 右栏宽度 240px，保留批次/晶圆/编带编号，移除设备状态、连接状态和当前操作员。
- 特殊功能按钮单列依次为整机复位、开始、单步、清除报警、停止供料、设备参数、配方参数。
- 新增 SwitchRecipe / SingleStep / ClearAlarm / StopFeeding 权限，可在权限管控中配置；默认管理员和工程师可切换配方、单步及清除报警，停止供料默认所有角色可用。
- 设备动作沿用当前 SpecialActionCommand 的权限检查及操作日志入口；当前应用尚未接入整机流程接口，不将按钮点击等同于硬件执行成功。

## 路径管理

- 系统设置二级菜单 PathManagement，默认管理员/开发者可用，沿用可配置功能权限；保存时再次校验权限。
- 软件、设备、配方为 JSON 文件路径；日志为目录。支持浏览或输入，相对路径按程序运行目录解析。修改为草稿，取消恢复已保存值。
- 保存先校验路径及目标占用，保留旧文件并复制已有设备/配方参数；成功后现有配置服务随软件参数切换新路径，日志服务同步切换，不搬移历史日志。
- 不覆盖其他配置文件；禁止配置文件重名、文件/目录冲突、日志目录覆盖新旧配置及启动定位文件，以避免日志清理误删配置。
- 软件参数路径被移动时，固定启动位置 Config/App/SystemConfig.json 保留软件参数位置定位信息；实际软件参数文件保存全部路径和软件设置。再次启动读取实际文件。
- 保存失败保持旧配置及路径，清理本次创建的参数副本；页面保留草稿并显示原因。日志切换失败时恢复之前的日志选项。
- 日志页保留查看、保留天数和容量配置；目录仅由路径管理修改。
