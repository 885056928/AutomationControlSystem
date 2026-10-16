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
- 初始账号密码为 123456，数据库中仅保存加盐哈希；不要求首次登录改密。Main 由开发者管理下级密码、管理员管理工程师和操作员密码，工程师和操作员不可自行改密；开发者密码仅由 Tool 维护。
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

## 轴与数字 IO 控制

- 两页共用控制卡、连接和运行快照；初始未连接，进入页面读取规格，不自动连接、不轮询。
- 轴/点位以稳定编号选择，支持空列表和非连续编号；选中对象消失后清除或选首个有效对象，不向失效对象发送命令。
- 数值按当前文化解析，速度须大于零，移动/回零须使能。普通命令忙碌期间禁用，停止和急停仍可执行；执行入口重新检查功能权限。
- DI 只读；DO 写入后根据真实回读展示，回读失败保留旧快照但标记未确认，禁止继续运动或输出写入，刷新成功后恢复。
- 页面状态与错误反馈保持固定位置，仿真操作明确提示不会下发真实设备。
- 关闭或重新登录先执行原有权限草稿离开检查，再取消并等待活动命令、释放共享驱动，最后关闭窗口或打开登录窗口。

## Tool 导航与状态栏

- 左侧第一个菜单为数据库；右侧 ContentControl 展示 SQLite 表格和字段编辑容器，数据只通过打开、刷新或保存等明确命令读写。
- 底部左侧版本、中间操作反馈、右侧当前时间；时钟每秒在 UI Dispatcher 更新，关闭窗口解除计时器订阅。

- Tool 菜单配置在启动时读取，缺失时创建默认值，修改后重启生效；已存在的菜单配置不被默认值覆盖。全部隐藏时菜单和页面容器为空，损坏或非法路由配置明确报告后停止启动。

- Tool 当前启动只加载 AppMenuConfig.json，不加载软件、设备、配方配置，也不自动生成这些文件；数据库只在用户选择已有文件后打开；旧参数页面已移除。

- Main / Tool 各自加载 Config/App/AppMenuConfig.json，共用 AppMenuItem（含 Children）与 AppMenuConfigService。Main 配置可见性和真实权限共同过滤，空分组不显示；保留二级导航和本地化，配置错误保持登录页可恢复。两者共享菜单项和键盘交互样式。

- Tool 数据库页：选择文件和表、分页浏览、新增/修改保存或取消、删除再次确认；编辑及确认期间冻结导航。外部记录或表结构变化会拒绝过期写入，数据库约束失败保留编辑内容。

- Tool 菜单配置页：默认首次切入才加载开发目录中的现有 Main 文件；支持选择 Main.exe、Tool.exe 或菜单 JSON，按文件内容显示 Main 两级或 Tool 单级菜单、新增分组/已有页面、移动子菜单、保存和取消。草稿不直接写文件，取消恢复上次保存状态；二级菜单路由必须已在 Main 实现，保存后重启 Main 生效。

## Tool IO配置

- 菜单按 `IoConfig` 路由匹配，升级时只补齐缺失菜单，保留现有可见性、标题和顺序。
- 输入/输出按文件归属维护，不从编号前缀推断方向；加载目标与写入目标一致，页面展示实际文件路径。
- 表格只读，新增/修改为独立草稿；保存校验编号和名称非空、同文件唯一，取消不写入。
- 删除前页内确认；编辑和确认期间冻结文件选择与点位选择。外部修改拒绝过期写入，失败保留草稿与可重试反馈。

- IO 搜索覆盖编号、名称、描述、分组、线标，包含匹配不区分大小写，搜索词去首尾空格；清空恢复完整列表。切换方向保留搜索词；被筛除的选择清除或选择首个可见点位，编辑/确认期间禁止改变搜索；保存与删除始终操作完整已加载集合。

- IO 控制列表以输入/输出配置为准，保留文件顺序和未启用点位；仅同方向完整编号唯一匹配后显示控制卡回读，反向配置转换逻辑值及输出值。刷新先加载配置再回读；配置失败停止输出操作，未匹配与状态未知不得当作 OFF。

- 输入 IO 只显示状态；输出逐行切换使用点击行的地址和已确认逻辑值，结果仅由真实回读更新，不依赖当前选择。连接、配置启用、编号匹配、状态确认、空闲、权限及急停检查适用于逐行切换；回读失败清除确定的 ON/OFF 显示并禁止继续切换。

- IO 控制表格配置列只读、禁止新增删除和排序，保持配置文件顺序；输入表格八列、输出表格九列，输出操作绑定点击行。状态/操作列靠前，其他字段可横向滚动，滚动和选中不改变输出值。

- Tool 轴配置使用完整已加载轴列表保存，搜索只影响显示。编号采用独立文本草稿，非法/负数/溢出输入不能保存旧整数；同文件编号和名称唯一，名称、类型必填。取消不写文件、删除须确认，文件路径和搜索在草稿及确认期间冻结；过期文件拒绝覆盖。菜单按 AxisConfig 路由，只补齐缺失入口。

- Tool 的 IO配置与轴配置通过“选择文件”打开已有 JSON，选中后直接加载，保存和删除写入该完整路径（支持自定义文件名）。标准 InputConfig.json / OutputConfig.json 自动匹配输入/输出方向，自定义 IO 文件沿用所选方向；选错配置类型时提示错误且不写文件。取消文件选择保持当前内容，编辑取消及外部文件变更保护保持不变。

- 轴控制页顶部提供群组、轴选择与实时搜索。群组来自 `Config/Machine/AxisConfig.json`，默认全部，空分组显示“未分组”；无搜索词时显示所选群组全部轴，搜索时跨群组按编号、名称、描述、分组或类型匹配，忽略大小写及首尾空格。清空搜索恢复当前群组。上方只读表格按配置顺序显示轴位置、使能、报警、回原和运动状态，选中行高亮并与轴下拉框联动。 下方按回原、相对、绝对、速度运动和 Jog 展示所选轴的只读速度参数，并提供使能、去使能、回原、绝对/相对运动和停止操作。速度来自轴配置旁的 `AxisSpeed/<轴名称>Speed.json`；浏览不创建、迁移或改写文件，缺失时提示并展示默认值，损坏时清空参数并报错。回原沿用控制器设置，移动仍使用操作区输入速度，不自动下发整组速度参数。 运行状态仅按配置轴名称与控制卡 AxisId 唯一匹配，未匹配、重复匹配、未连接或状态未确认时显示未知状态并禁止普通运动。首次进入不自动选择轴；筛选隐藏所选轴后清空选择，避免命令目标自动改变。空配置、缺失或损坏文件显示反馈并清空配置，不生成替代文件。后台权限、忙碌与急停门槛保持不变。

- 轴控制和 IO 控制移除顶部连接/仿真/急停面板，主内容上移并填充可用区域；后台权限、连接和状态确认门槛不变。

- IO 搜索从完整输入/输出集合匹配，忽略所选群组，清空后恢复当前群组；筛选不改变控制卡状态，隐藏点位不作为可写目标。没有匹配时显示提示，状态更新保留筛选条件，群组删除后回到全部。
