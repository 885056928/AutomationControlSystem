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
- 重复启动提示：`WpfControlLibrary.Controls.MessageDialog`，使用既有工业主题和主操作按钮；提示文案按需求固定为中文。
- 参数窗口统一使用左侧 220px 菜单、16px 间距、右侧内容容器。设备参数仅包含“设备信息”页，配方参数仅包含“配方信息”页；共享样式位于 `WpfControlLibrary/Themes/ParameterWindow.xaml`，使用 Main 的动态主题资源。
- 主界面右栏宽度 240px：当前配方下拉框及追溯编号 → 特殊功能标题 → 整机复位、开始、单步、清除报警、停止供料、设备参数、配方参数，按钮单列排列；不再显示设备状态、连接状态和当前操作员。
- 产品信息页使用可换行的指标卡，按设备时长和产量效率分组。数值用等宽字体，当前报警状态使用主题警示色。

- 参数编辑窗口使用 12px 圆角和透明留边。外阴影单独绘制，面板描边使用主题资源。顶栏可拖动，底部固定取消与保存。编辑框复用 `ParameterEditorStyle`，采用主题动态颜色与琥珀键盘焦点边框。

- 系统设置 → 路径管理：四个纵向路径输入框与浏览按钮，底部固定取消/保存和状态反馈，复用 ParameterEditorStyle 与 ManagementActionButtonStyle。日志页仅编辑保留天数/容量，不再编辑日志目录。

- Tool 主界面：沿用 ToolTheme 工业主题，左侧 180px 功能菜单、12px 间距、右侧内容容器；30px 底栏左侧版本、中间操作反馈、右侧时间。数据库工具栏随内容宽度换行，表格按 200 条分页；字段编辑在右侧独立容器，保存/取消固定显示，删除采用统一弹窗确认。

- 轴控制与 IO 控制复用 ManagementStyles / ParameterWindow 的动态主题：页面直接显示轴筛选、状态总览与参数/操作区或 DI/DO 两列容器，底部固定结果反馈；移除顶部控制卡连接面板。

- Tool 左侧菜单由程序目录 Config/App/AppMenuConfig.json（JSON）生成；Title 显示、Name 稳定路由、IsVisible 过滤、Remark 提示。配置顺序与标题不参与页面路由。

- Main / Tool 菜单使用共同的数据模型、JSON 服务及 WpfControlLibrary/Themes/AppMenu.xaml 模板；规范详见 docs/app-menu-config.md。主菜单字号 13/10、项 padding 12,10、圆角 4、选中与键盘焦点为琥珀左侧指示线；Main 二级菜单仅调整横向间距。

- Tool → 菜单配置：沿用工业主题，顶部明确目标文件，左侧 280px 两级菜单树，右侧可滚动属性编辑及分组调整；底部固定保存/取消。保留 Main 的语言资源键并展示中文标题；保存仅写入已加载文件，根据文件内容匹配 Main 两级或 Tool 单级菜单，保存写回已加载文件。

- Tool → IO配置：复用 ToolTheme，顶部方向与配置文件路径，左侧只读点位表格，右侧 280px 草稿编辑器；保存/取消固定在编辑区底部，删除采用统一弹窗确认，路径和操作反馈保持可见。

- Tool → IO配置：搜索区位于列表操作按钮下方，复用 ToolTheme 的输入框与按钮，固定展示匹配数量；使用明确的搜索标签、字段提示和无匹配反馈。

- IoControlView 沿用左右 DI/DO 容器，输入/输出使用只读 DataGrid 表格；编号、状态和输出操作列靠前，配置字段横向滚动查看，长列表使用行/列虚拟化。选中单元格保持深色主题，状态区分 ON/OFF、未确认、未匹配、未启用。

- IO 点位状态使用 16px 指示灯和文字双重表达，ON 为绿色、OFF 为深灰；输出表格操作列提供独立切换按钮，复用运控按钮样式与键盘焦点。
- Main 的 IO 窗口日志位于两张表格下方，复用运控面板和只读文本样式，记录新增时滚动到末尾。清空日志和导出日志接在搜索清空按钮后，窄窗口随工具栏换行。

- Tool → 轴配置：复用 IO 配置页的工业主题、搜索工具栏、左侧表格与右侧 280px 草稿编辑区，保存/取消固定底部；两页共用默认设备配置路径定位和深色选中单元格样式。

- Tool 的 IO配置与轴配置通过“选择文件”打开已有 JSON，选中后直接加载，保存和删除写入该完整路径（支持自定义文件名）。标准 InputConfig.json / OutputConfig.json 自动匹配输入/输出方向，自定义 IO 文件沿用所选方向；选错配置类型时提示错误且不写文件。取消文件选择保持当前内容，编辑取消及外部文件变更保护保持不变。

- 轴控制页采用仪表式布局：左侧为群组、全局搜索及轴卡片；右侧依次为所选轴的实时状态、手动运动及窗口日志，速度参考参数在操作区展开查看。停止轴位于右侧状态区的使能按钮前。容器变窄时改为上下排列，并保留当前轴及输入值。左侧轴列表保留圆角、选中红框及浅绿/浅红/浅灰状态配色，点击后显示对应轴。搜索仍跨群组匹配编号、名称、描述、分组或类型，清空后恢复所选群组；筛选隐藏当前轴时清空操作目标。 右上显示当前位置、使能、正限位、负限位、原点信号、回零完成、运动及报警状态。运行状态仅按配置轴名称与控制卡 AxisId 唯一匹配；未匹配、未连接或状态未确认时显示未知并禁止普通运动。限位和原点信号允许未提供，未提供不显示为 OFF；原点传感器与回零完成是不同状态。 速度参数仍按回原、相对、绝对、速度运动和 Jog 分组只读显示，浏览不创建或改写文件。中部提供使能、去使能、相对/绝对运动、正向/负向速度运动、回零及停止；回零沿用控制器设置，运动使用操作区输入速度，不自动下发整组参数。速度运动由 Motion 公共入口下发，既有驱动未实现时明确返回不支持；仿真只返回运行/停止状态，不虚构连续位置变化。 窗口日志逐次记录请求时间、操作编号、轴、输入参数，以及实际成功/失败返回、异常或取消。切换所选轴不改变已发操作的日志归属。清除只清空此窗口列表，导出通过保存文件对话框选择位置，以 UTF-8 文本保存选择路径后当前显示列表的快照，不读取系统历史日志，也不追加之后产生的记录。导出失败保留窗口日志并显示错误。页面切换沿用本次 Main 会话的日志，重新启动不恢复；原有系统日志机制不变。

- Tool 速度配置沿用 ToolTheme：顶部轴清单文件及轴名称选择，左侧参数组菜单，右侧可滚动字段，底部固定保存/取消及文件反馈；共享七项运动曲线定义，深色输入框与工业主题下拉框保持一致。

- 轴控制和 IO 控制移除顶部连接/仿真/急停面板，主内容上移并填充可用区域；后台权限、连接和状态确认门槛不变。

- IO 控制顶部增加主题一致的群组下拉框、搜索输入框和清空按钮，窄窗口自动换行，匹配数量与跨群组搜索提示固定在工具栏；不恢复已删除的连接面板。

- 轴控制页样式与卡片资源统一定义在 `Pages/Resources/AxisControlStyles.xaml`：宽布局左栏为 220，轴项随列表宽度拉伸、高 82、圆角 8、内边距 12、纵向间距 8；未使能/未知 `#E2E5E8`，使能 `#DDF1E2`，报警 `#F7DADA`，文字 `#25313A`，选中边框 `#D32F2F`。主体按实际内容高度滚动，页头停止入口保持可见；参考参数展开时增加容器高度，保证日志不被裁切。状态灯同时使用文字表示，键盘焦点可见。

- Tool 轴配置与 IO 配置复用既有表格列和右侧草稿输入样式增加 ControllerId 控制器标识，空值表示未指定；列标题、可定位标签及输入框均使用“控制器标识”，搜索范围包含此字段。

- Main 登录成功后在登录页完成控制器及主模块初始化，再显示主窗口；底部版本号与时钟之间显示本地化连接进度或结果；中间列占剩余宽度，长消息省略并提供完整悬停提示，避免挤压时钟。沿用主题文本色及读屏状态通知，不恢复已移除的连接面板。

- `YK_Ethercat.Tool/Views/MainWindow.xaml` 复用 IndustrialTheme、ParameterWindow、AppMenu 和 DiagnosticStyles，保留石墨灰、琥珀强调、圆角与键盘焦点。左侧 180px 菜单提供系统、轴控制、IO控制和 PDO/SDO，右侧 ContentControl 占满剩余空间，Selectors/DiagnosticPageTemplateSelector 按显式模板切页。已删除通用指令页及其搜索、JSON 编辑和参数模板，也删除日志视图、清除/导出与日志栏分隔条。默认系统页提供连接、断开、冷复位和热复位；冷复位间隔 1000ms，热复位主站 A（含其他节点），确认默认焦点为取消，支持 Escape。主窗口共享控制器、确认状态及任务跟踪，切页不下发运动指令；底栏依次显示版本、连接状态、实际返回/错误和时间，长消息省略并提供完整悬停提示，最小窗口 980×720。

- 优易控工具 AxisView：固定顶部轴工具栏第一行用 Grid 对齐“读取所有轴”、实际轴号下拉框及只读理论/实际位置快照，控件高度统一 44；停止轴放在下一行，与使能、去使能、清报警并列；其下使用回零、相对、绝对、速度运动、往复运动五个选项卡，选项卡内参数按三列排列，内容可滚动。标签使用主题前景色，数值输入复用 ParameterEditorStyle，下拉框复用 IndustrialComboBoxStyle。轴指令点击后固定参数直接执行，移除确认面板及确认焦点处理；执行期间停止始终可见可用。断开后废弃已读列表与选择，切页不自动运动，轴页重新显示后恢复只读轮询。选择轴号及读取列表后默认选中首轴时，自动读取该轴的位置与状态；顶部六个状态区用指示灯和文字显示使能、原点、正负限位、轴报警和驱动器报警，未知明确标记，报警代码通过悬停查看。

- IndustrialComboBoxStyle 弹出列表宽度绑定所属 ComboBox 的 ActualWidth，保持与输入区域等宽；短选项不收缩弹层，长列表沿用内部纵向滚动。

- AxisView 可见且已连接、已选择有效轴时，位置和状态按完成后 500ms 间隔自动读取；移除手动位置/状态按钮，并显示间隔说明。切页、忙碌、待确认、断开与退出期间暂停，不重叠读取；成功保留既有底栏反馈，失败清除快照并显示错误，关闭等待 SDK 读取完成后解除计时事件。

轴号和速度运动方向下拉框展开期间暂停自动读取，防止轮询短暂禁用控件导致弹层自动关闭；关闭列表后恢复 500ms 读取，选择轴号后的即时读取保持不变。

- 轴控制的使能、去使能、清除报警和停止按钮直接执行，复用 Hardware 路由、忙碌门控和底栏反馈；五类轴运动也直接执行；系统页冷/热复位使用统一弹窗和默认聚焦取消。

- 运动选项卡复用 DiagnosticStyles 的 DiagnosticMotionTabs / DiagnosticMotionTab，选中项使用琥珀文字与底部指示线，键盘焦点使用琥珀边框；三类常规速度参数共用一个表单模板，草稿相互独立。回零提供专用表单。所有输入沿用 ParameterEditorStyle；数字输入框有焦点时暂停轮询，避免编辑被禁用中断，点击运动按钮后校验并通过 Hardware 直接执行。

- 轴运动区域使用剩余高度约束 TabControl，标题常驻；每个选项卡内部以星号参数视口和自动高度执行区排列，只有参数滚动。已移除轴指令确认区，原始状态最多 80px；验证最小窗口中五类运动按钮均位于可视区，滚动参数不移动按钮。

轴页进一步压缩顶部状态区，将运动参数改为三列，提高可见参数数量；选项卡参数仍独立滚动，执行按钮固定。设计期预览改为 1000×720，避免原 450 像素预览高度挤掉参数区。

- 运动选项卡标签头高度 44、最小宽度 110，以横向底线串联；默认透明无独立边框，选中为抬升表面背景和琥珀底线，悬停浅亮，键盘焦点单独描边。

- 运动标签的选中底线与标签等宽，不保留端部缩进；标签间距 8。键盘焦点指示内缩至标签内部，仅在标签本身获得焦点时显示，不因参数编辑而绘制外边框。

- 优易控工具往复运动追加在第五个选项卡，沿用统一标签头、独立参数滚动和底部固定操作区。两点位置、次数、单段超时按两列输入，速度沿用公共三列表单。点击后固定参数直接启动，运行中锁定输入；上方停止轴始终可用，退出会先取消循环再等待硬件停止与释放。往复期间位置/状态由执行循环回读并回到界面线程显示。

- 优易控工具 IO控制使用 `IoView` / `IoViewModel`，沿用主窗口容器、工业主题、底栏反馈及忙碌门控。顶部仅保留扫描/取消、说明及扫描反馈；左右圆角面板内显示输入/输出标题、监控位地址计数和占满剩余高度的只读表格。删除手动地址输入、快捷状态、添加及快捷切换区。状态同时使用指示灯与 ON/OFF/未知文字，表格输出逐行切换前读取实际值、只写指定单个位并回读；未知或失败不假设为 OFF。每轮完成后间隔 500 ms，切页、确认及忙碌期间暂停，退出等待真实调用返回后释放。

- IO 页轮询期间表格行操作保持可用。接收切换后固定目标并锁定重复提交，等待当前轮询真实完成，再串行读取、切换及回读；排队操作优先于本轮剩余读取。移除点位后忽略在途回填，退出期间不再执行尚未开始的写入。

- 系统页冷/热复位使用页面中央的模态遮罩确认弹窗，沿用 CanvasBrush、SurfaceBrush、AccentBrush 和现有按钮样式；只展示“是否执行冷复位/热复位？”与取消、执行，不渲染原始指令和参数。默认聚焦取消，Tab 焦点循环、Escape 取消并恢复来源焦点；背景操作由既有确认门控禁用。执行中底栏使用中文操作名称，SDK 请求参数及错误传播保持。

- PDO/SDO 页由 `PdoSdoViewModel` 管理，共用目标选择与 Hardware 会话；使用现有工业主题、标签和选项卡。参数区域独立滚动，执行按钮及只读结果保持可见，980×720 可操作。地址、长度和数据范围即时校验；离线显示连接指引，忙碌期间固定参数。SDO 明确区分提交、未完成、有效完成与失败，最新队列显示原始目标，切换目标/断开/复位后废弃索引，避免旧结果误用于新目标。

- 统一提示组件为 `WpfControlLibrary.Controls.MessageDialog`，独立窗口入口为 `Services/MessageDialogService`，所有信息/错误提示窗、删除/权限保存及复位确认复用该组件。宽度不超过 520、圆角 8、内距 24，背景使用 CanvasBrush 遮罩，卡片使用 SurfaceBrush，普通/确认采用 AccentBrush，错误采用 DangerBrush，图标与文字共同表达类型。控件按钮圆角 4，沿用主题颜色并提供独立焦点边框。正文长文本独立滚动、操作区常驻；确认默认取消，Escape 取消，关闭恢复来源焦点，打开时阻断同窗口背景键鼠输入。默认按钮和标题通过 Language 中英文资源提供，业务可覆盖文本；表单窗口和文件选择不属于消息弹窗。

- IO 监控点通过硬件扫描建立，地址不可编辑；列表仅属于本次工具会话，切页和断开保留列表，退出不保存，不覆盖 Main 配置。两侧表格各自滚动，980×720 下可操作。


- IO控制扫描入口位于固定页头，旁边显示取消，结果区域显示有效字节及新增位地址数；映射不代表物理通道数/在线状态的说明常驻。沿用现有按钮、文本色和 LiveSetting。两侧监控列表使用只读 DataGrid，字节/位、状态和操作列清晰排列，保持原切换/移除命令；表格占剩余高度并各自滚动以适应 980×720。扫描期间固定列表，取消/失败不合并部分发现，已有点位保留，操作完成后恢复原轮询。

- 优易控工具 IO 表格参照 Main IoControlView：表头高 34、行高 38，交替行使用 SurfaceBrush / SurfaceRaisedBrush，选中/失焦均保持 TextPrimaryBrush；状态使用 12px 指示灯及文字。共享样式移至 WpfControlLibrary/Themes/MotionTable.xaml，Pages 保留原资源键通过合并字典引用，Tool 直接复用公共样式。工具列仅显示实际拥有的字节、位、状态及命令，不虚构 Main 配置中的名称、描述等字段。顶部扫描及说明保持紧凑，表格保留行/列虚拟化和内部滚动。

- 优易控工具 IO 表格首列为各方向从 1 开始的连续序号，移除后重排，追加扫描点位接续编号；序号不参与寻址。各列使用相同星号权重，序号/字节/位最小宽 42，状态 64，操作 50，表头和单元格内容居中；继承 MotionTable 主题与虚拟化，不改变 Main 页面样式。980×720 与 1280×820 下全部列可见。

- 优易控工具启动显示主窗口后自动连接本机 Runtime，一次失败后由系统页手动重试；底栏沿用既有进度和错误反馈。每次进入轴页自动发现轴并读取快照，保留仍存在的原选择；进入 IO 页自动扫描并合并映射，保留扫描取消和手动刷新入口。重复 Loaded 复用当前进入任务，原有全局忙碌与退出等待保持，不自动运动或写输出。

- Main 整机复位采用共享 MessageDialog 的 IsBusy 等待变体：保持既有 520px 最大宽、24px 内距、8px 圆角、SurfaceBrush 与 AccentBrush，正文“正在复位…”，下方使用主题色 6px 不确定进度条。无确认或取消按钮，背景输入阻断，焦点留在弹窗；进度及完成提示分别位于两个独立所属窗口中，主界面不再叠加这两类提示。实际回零完成后先关闭进度窗口并退出模态循环，再显示另一个“整机复位完成”窗口，完成窗口改用 TimedMessageDialog，显示关闭按钮；从加载并显示起计时 3 秒后自动关闭，也允许手动提前关闭，关闭后恢复整机复位按钮可用状态及焦点；失败或退出直接结束等待。深浅主题均经 MessageDialogTests 运行与截图核对。

- 登录到主界面的过渡保持登录页原界面，不显示初始化弹窗或等待提示；等待期间禁止重复认证，初始化就绪后才显示完整主窗口。有权限的用户首次看到整机复位和开始即能操作；初始化失败显示统一 MessageDialog 错误弹窗，保留登录错误文本；确认关闭后允许重试。


- 定时信息提示复用 MessageDialog 的圆角、字号和主题，不引入另一套弹窗皮肤。TimedMessageDialog 显示正文和可手动操作的“关闭”按钮，不显示业务进度条；默认 3 秒自动关闭，AutoCloseDelay 可设置。保留键盘确认、Escape 和关闭后的焦点恢复。


- Main 右侧原开始按钮复用既有样式与 Start 命令参数，文字绑定 StartButtonText：空闲为“开始”，运行中为“暂停”，协作暂停后为“继续”。主模块三阶段持续循环，子模块完成一轮后保持暂停/继续文字，不自动切回开始；整体运行结束或线程退出后才恢复开始；文字变化不改变按钮尺寸或布局。运行及暂停时整机复位禁用，整体运行结束后恢复，权限约束不变。


- 右侧单步按钮复用既有按钮及 SingleStep 命令参数，运行开始前、正常运行中和单步尚未完成时禁用。单步完成三阶段循环后自动暂停，主按钮显示继续；再次单步执行下一循环，继续则恢复连续运行。自动暂停后的文字和可用状态复用现有时钟刷新，不新增窗口或计时器。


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

## 模块测试页面

- 入口为 Main 的运动控制二级菜单，路由和权限标识均为 ModuleTest。
- 页面使用左右布局。左侧 200px 模块树按层级缩进，分支箭头控制展开，选中项使用主题金色描边。右侧上部显示所选模块、实时状态和阶段操作，下部显示测试记录。操作按钮随宽度换行，长内容可滚动。
- 复用 MotionControlStyles 的 MotionPanel、按钮、ParameterWindow 的列表项和 ParameterEditorStyle 日志框，保持深浅主题、圆角、黄色情态强调与红色停止操作一致。文本使用 LanguageManager 和中英文资源，不另设本地化来源。
- 页面加载时以 200ms 刷新状态，离开页面停止显示刷新；阶段执行仍由原模块线程推进，不用刷新周期判断动作完成。
- 模块列表显式使用 ParameterMenuStyle、ParameterPanelStyle；条目在既有 ParameterWindow 列表项基础上设置主题前景色、紧凑留白和选中加粗，保留圆角与金色焦点标记。长名称单行省略并提供完整提示，不显示横向滚动条，避免页面模板中出现系统白底与浅色文字组合。

## Main 轴控制台视觉与自适应

保持左侧群组、搜索和轴卡片菜单，右侧分为状态与公共操作、五个运动选项卡、日志三个区域。理论/实际位置分别用 MonoFont 大字显示，三位小数；使能、正负限位、原点与驱动报警集中呈现，未知不冒充正常。停止轴、使能、去使能、报警清除、清除日志和导出日志按此顺序位于状态区。

回原、相对、绝对、Jog、往复复用 WpfControlLibrary/Themes/MotionTabs.xaml 的标签头（YK_Ethercat.Tool 沿用原样式别名），在 Pages 的 AxisControlStyles.xaml 定义页面变体。参数表单按可用宽度换行并内部滚动，触发按钮在表单下方独立显示；字段按项目主题编辑器呈现，未选轴也保留禁用字段及选轴提示。每页在运动触发按钮后放置“保存到本地”，保存反馈位于按钮下方；速度保持独立草稿，只有显式保存才写入当前轴文件的当前运动组。右侧按实际高度预留日志区域，680px 以下改为上下布局；重排不改参数、不触发运动。主面板沿用 SurfaceBrush、状态区 SurfaceRaisedBrush、圆角与金色执行/红色停止描边，不新增渐变或阴影。
