# AutomationControlSystem
设备控制系统

## 程序图标

Main 主程序使用蓝色设备控制面板、状态指示灯与齿轮图标，图标源文件位于 `Main/Assets/AppIcon.png`，Windows 图标位于 `Main/Assets/AppIcon.ico`。ICO 包含 16、24、32、48、64、128、256 像素尺寸，编译时通过 `ApplicationIcon` 嵌入主程序。

## 主界面页面容器

主界面移除页面容器上方的一级菜单标题、页面标题及说明文字，内容页直接占用上方释放的空间。左侧一级菜单、底部二级菜单与右侧操作区保留原有布局。

## 主界面编号显示

批次编号、晶圆编号和编带编号采用只读输入框显示，不能编辑；高度与当前配方下拉框统一为 36，标签列共享宽度，四个显示框保持等宽对齐，正常显示时行间距统一为 8；没有配方提示时不占用额外空行，切换失败等提示仍正常显示。

## 设备配置追溯编号

BasicConfig 在 `Config/Machine/SystemConfig.json` 的 `parameters` 集合中保存 `BatchNumber`（批次编号）、`WaferNumber`（晶圆编号）和 `TapeNumber`（编带编号），默认空字符串。旧文件加载时只补齐缺失字段，保留已有值。设备参数的设备信息页可编辑这三个编号，保存成功后同步运行参数与主界面；取消不保存。软件启动及参数路径切换后，从设备配置恢复编号。

## 主界面齿轮入口与批次窗口

当前配方、批次编号、晶圆编号和编带编号后增加齿轮按钮。配方入口打开配方参数，晶圆/编带入口打开设备信息并定位对应编辑框。批次入口打开批次管理窗口，显示当前编号并支持新建；新建沿用设备参数编辑权限，保存后更新 BasicConfig 与主界面，已有编号禁止直接覆盖。批次窗口采用圆角边框与自定义可拖动标题栏，仅保留新建批次和关闭按钮；已删除结束批次按钮及相关说明。

## 批次窗口项目归属

批次窗口 XAML、后台代码和 ViewModel 已迁入 `Windows` 项目（`Views` 与 `ViewModels` 目录）。Main 仅保留窗口入口和保存后的显示刷新；批次权限与保存行为不变。

## IO 本地配置

`IoPointConfiguration` 包含 `ID`、`Name`、`Description`、`Group`、`Tube`、`Reverse`、`IsEnable` 七个 JSON 字段。输入文件为 `Config/Machine/InputConfig.json`，输出文件为 `Config/Machine/OutputConfig.json`，均使用点位数组；两个标记使用 JSON 布尔值。`IoConfigService` 提供分别加载/保存方法，复用现有原子 JSON 保存机制。Main 启动时创建缺失文件，已有文件及构建时的现场配置不被默认值覆盖。

`Main/Config/Machine/InputConfig.json` 已导入用户提供的 160 个输入点位（`I0000.00` 至 `I0004.31`），保留编号、名称、描述、分组、线标和预留点位，将反向、启用标记转换为 JSON 布尔值。`Main/Config/Machine/OutputConfig.json` 已导入用户提供的 128 个输出点位（`Q0000.00` 至 `Q0003.31`），同样保留七个字段和预留点位；配置方向由文件区分。开发环境的 Main Debug 运行目录同步了输入、输出数据，Tool 选择对应文件后即可查看。

## Tool IO 配置维护

Tool 增加名称为“IO配置”、路由为 `IoConfig` 的菜单，启动时仅补齐缺失入口并保留原菜单设置。页面可选择 JSON 配置文件，分别维护 `InputConfig.json` 和 `OutputConfig.json` 的七个字段。支持新增、修改、保存、取消和页内确认删除；编辑不提前写文件，外部文件变化时拒绝过期保存。开发环境默认指向对应 Main 输出目录的 `Config/Machine`，部署后可明确选择目标文件。保存后 Main 下次加载配置时读取更新。

IO 点位列表在选中、失去焦点和编辑锁定时保持深色单元格背景，避免系统浅色选中背景导致数据文字看不清。

IO 配置列表增加实时搜索：按编号、名称、描述、分组或线标进行包含匹配，不区分大小写并忽略搜索词首尾空格；支持清空、匹配数量和无匹配提示。输入/输出切换保留搜索词，编辑和删除确认期间锁定搜索；筛选只影响显示，保存保留未匹配的点位。

## IO 控制配置显示

IoControlView 按程序目录 `Config/Machine/InputConfig.json` 和 `OutputConfig.json` 的顺序显示点位，包括编号、名称、描述、分组、线标、反向和启用。点击刷新重新读取配置与控制卡状态；按方向和完整编号匹配回读，未匹配、未连接或回读失败时不显示为 OFF。未启用、未匹配、状态未确认以及急停时禁止输出操作；反向配置同时作用于显示逻辑值和输出写入。配置文件缺失、损坏或编号重复时提示错误并停止使用该配置，页面不自动生成替代点位。仿真卡默认 DI0/DO0 与现场 I/Q 编号不同，不按序号猜测映射；驱动应返回配置对应的完整编号。

IO 控制页面的输入点位增加状态灯与 ON/OFF 文字：绿色为 ON、深灰为 OFF，未确认/未匹配/未启用使用空心灯和明确文字。每个输出点位增加“切换”按钮，按该点位已确认的逻辑值切换 ON/OFF，不依赖当前选中行；写入和显示均应用反向配置，未提前显示请求值，结果以回读为准。未连接、未启用、未匹配、状态未确认、忙碌、急停或无权限时禁止切换。

IO 控制页面改为左右输入/输出表格，每行展示一个配置点位。编号和状态列靠前，输出表格额外提供逐行切换操作列；名称、描述、分组、线标、反向、启用字段可通过横向滚动查看。配置列只读并保持文件顺序，保留输入状态灯和输出回读控制规则；表格行/列虚拟化适用于完整输入与输出列表。

## 轴本地配置

`AxisConfiguration` 包含 `AxisNo`（整数）、`AxisName`、`Description`、`Group`、`Type` 五个 JSON 字段，配置列表保存在程序目录 `Config/Machine/AxisConfig.json`。默认示例为轴 0、X、X方向移动轴、Main、EtelAxis。`AxisConfigService.Load/Save` 复用现有 JSON 持久化机制；Main 启动时仅创建缺失文件，已有或损坏的文件不被默认配置覆盖，构建和发布也不覆盖现场文件。轴类型保留字符串，目前作为参数保存，不自动创建或连接驱动。

## Tool 轴配置

Tool 增加“轴配置”菜单（路由 `AxisConfig`），启动时只补齐缺失入口，保留已有标题、顺序和隐藏状态。页面以表格显示 `AxisNo`、`AxisName`、`Description`、`Group`、`Type`，支持搜索、新增、修改、保存、取消和页内确认删除。轴编号必须为非负整数，同文件编号和名称不能重复，名称和类型不能为空；保存仅写入已加载的轴配置文件，编辑及确认期间冻结文件路径和搜索，外部文件变更时拒绝覆盖并保留草稿。开发环境默认读取 Main 对应输出目录 `Config/Machine`，部署后默认程序目录的 `Config/Machine/AxisConfig.json`，可选择其他 JSON 文件。新增菜单重启 Tool 后生效。

## 现场轴清单

`Main/Config/Machine/AxisConfig.json` 已导入 XML 中的 35 个现场轴（编号 0–34），替换默认 X 轴示例。`AxisNo`、`AxisName`、`Description`、`Group` 对应 XML 的 BasicInfo 字段，`Type` 取 Axis.Instance 中的类名，均为 `AxisYK_Ethercat`。保留原顺序和原始描述文本，Main Debug 运行目录同步相同数据；Tool 轴配置页点击加载即可查看。当前模型仅保存上述五个字段，附件中的硬件、行程和其他运动参数未导入。

Tool 的 IO配置与轴配置通过“选择文件”打开已有 JSON，选中后直接加载，保存和删除写入该完整路径（支持自定义文件名）。标准 InputConfig.json / OutputConfig.json 自动匹配输入/输出方向，自定义 IO 文件沿用所选方向；选错配置类型时提示错误且不写文件。取消文件选择保持当前内容，编辑取消及外部文件变更保护保持不变。

## 轴控制参数显示

轴控制页增加只读轴参数表，按 `Config/Machine/AxisConfig.json` 的文件顺序显示轴编号、名称、描述、分组和类型，进入页面和点击刷新时读取。空配置、缺失或损坏文件显示明确反馈，不生成或覆盖文件；参数表与控制卡运行轴独立，选择参数行不会改变运动命令目标，不按配置顺序推断轴地址。表格复用 IO 控制页的共享运控表格样式，支持滚动查看。

## 优易控硬件底层项目

新增 `YK_Ethercat` 类库，依赖方向为 `Motion → Hardware → YK_Ethercat → 优易控官方 SDK`。SDK 默认从 `D:\YouKong\ProCon` 引用，可通过 MSBuild 的 `YouKongSdkDirectory` 覆盖；托管接口及对应位数的原生库复制到构建/发布输出，其他开发机和 CI 也须安装 SDK。现已提供分类底层封装，尚未实现 Motion 真机控制器适配，Main 继续使用仿真。构建、部署与资料位置见 [YK_Ethercat/README.md](YK_Ethercat/README.md)。

## 优易控接口源码

`YK_Ethercat/Vendor/Source/YKCat2.cs` 已从 `D:\YouKong\ProCon\lib\include\YKCat2.cs` 原样导入并参与编译，保留官方命名空间、注释及 P/Invoke 签名。项目不再引用或部署 `YKCat2.Net.dll`，避免重复类型；NoSys 托管接口及原生 SDK 库保持不变。此变更不连接设备。

## 优易控分类封装

`YK_Ethercat` 增加 `YkClient` 及 `Axis`、`Io`、`System`、`Pdo`、`Sdo` 五类底层入口，统一管理本地/远程连接和 SDK 返回码。支持轴参数与单轴运动、数字/模拟 IO、Runtime 系统及总线参数、PDO 16 位字数组读写和 SDO 命令队列；具体范围和调用示例见 [YK_Ethercat/README.md](YK_Ethercat/README.md)。失败抛出包含原始返回码的 `YkException`；不自动轮询、重试、复位或连接设备。Main 继续使用仿真，Motion 真机适配及真实设备验证尚未完成。

## 优易控项目文件分类

`YK_Ethercat` 按 `Core`、`Axis`、`IO`、`System`、`PDO`、`SDO` 分类封装代码，官方源码移至 `Vendor/Source/YKCat2.cs`。外部 DLL 在项目中按 `Vendor/Managed` 与 `Vendor/Native/x64`（或 x86）显示，实际 SDK 路径不变，构建和发布输出保持根目录加载方式；公共 API 不变。

## 硬件依赖层级

项目依赖调整为 `Motion → Hardware → YK_Ethercat → 优易控 SDK`：Hardware 直接引用 YK_Ethercat，Motion 保留 Hardware 引用并移除 YK_Ethercat 直接引用。功能接口和默认仿真行为不变。

## 单轴速度配置

按当前 `AxisConfig.json` 的 35 个轴（编号 0–34）生成 `Config/Machine/AxisSpeed/<轴名称>Speed.json`，每个轴一个文件。`AxisSpeedConfiguration` 包含 `AxisNo`、`AxisName`、`Home`（回原参数子项）、`Relative`（相对运动参数子项）、`Absolute`（绝对运动参数子项）、`JogVelocity`（手动运动速度）。

新建配置使用本文“轴速度默认值”，仍可用 `null` 表示未配置；已配置值须大于零，单位沿用各轴的现场标定（例如 mm/s 或 degree/s），不在此处进行单位转换。`AxisSpeedConfigService` 提供 `GetConfigPath`、`Load`、`Save`、`EnsureCreated`，复用原子 JSON 保存。Main 启动根据实际轴清单只补齐缺失文件，保留已有速度；坏文件和编号不一致明确报错、不覆盖。轴名称用于文件命名，轴编号用于归属校验；删轴后不自动删除旧文件。

本次只增加参数文件及持久化，不更改轴控制页或驱动的运动速度，也不自动下发设备；启用真机前须填写并核对各轴速度。开发环境的 Main Debug 运行目录同步了缺失文件，已有文件保持原值。默认 SDK 项目文件规则不会在构建或发布时复制这些源配置覆盖运行配置。

## 回原参数子项

保留顶层轴名称 `AxisName`，回原参数统一放在 `Home` 子项中：

| 字段 | 含义 |
| --- | --- |
| `Mode` | 回原模式编号，按所用驱动配置 |
| `SearchVelocity` | 搜索速度 |
| `CrawlVelocity` | 爬行速度 |
| `Acceleration` | 加速度 |
| `Jerk` | 变加速度 |
| `Offset` | 回原偏移，可为正、负或零 |
| `ClearPositionAfterHome` | 回原后是否清除逻辑坐标，不代表驱动器编码器清零 |

回原模式、偏移和清除坐标标志默认 `null`（未配置），速度与加速度采用本文默认值；搜索/爬行速度及加速度一旦配置必须大于零。变加速度的零值与符号含义由驱动和速度曲线决定，不擅自填写。Jog 速度保持顶层字段；相对运动使用 Relative 子项，绝对运动使用 Absolute 子项。

兼容读取旧 `HomeVelocity` 和 `HomeLowVelocity`，分别作为 `Home.SearchVelocity`、`Home.CrawlVelocity` 的缺省来源，新子项中已有的非空值优先，与 JSON 字段顺序无关。读取不改写现场文件，显式保存后只写新结构。源配置 35 个文件已更新；同名速度 CLR 属性保留作调用兼容。此变更仅影响配置，不下发回原或清零指令。

## 相对运动参数子项

相对运动参数放入 `Relative` 子项，包含 `Velocity`（运行速度）、`StartVelocity`（启动速度）、`StopVelocity`（停止速度）、`Acceleration`（加速度）、`Deceleration`（减速度）、`AccelerationJerk`（加速段变加速度）、`DecelerationJerk`（减速段变加速度）。

新建时七项采用本文默认曲线，仍允许显式保存 `null`（未配置）。运行速度、加速度和减速度配置后须大于零；启动速度、停止速度及两段变加速度可为零、不能为负。单位沿用轴现场标定，速度曲线及实际驱动支持范围须在下发前确认，本次不自动下发运动参数。

兼容读取旧顶层 `RelativeVelocity` 作为 `Relative.Velocity` 的缺省来源；新子项非空值优先，读取不重写现场文件，显式保存只写新结构。原 CLR 属性保留作调用兼容。35 个源文件和未被修改的开发运行配置已更新，轴名称、回原子项、绝对速度和 Jog 速度保持原值。

## 绝对运动参数子项

绝对运动参数放入 `Absolute` 子项，包含 `Velocity`（运行速度）、`StartVelocity`（启动速度）、`StopVelocity`（停止速度）、`Acceleration`（加速度）、`Deceleration`（减速度）、`AccelerationJerk`（加速段变加速度）、`DecelerationJerk`（减速段变加速度）。

字段复用 `AxisMotionConfiguration` 公共定义，Relative 与 Absolute 各自持有独立实例，修改绝对运动参数不改变相对运动参数；原 `AxisRelativeMotionConfiguration` 类型保留兼容已有调用。新建参数采用本文默认曲线，仍允许显式 `null`。运行速度、加速度和减速度配置后须大于零；启动/停止速度和两段变加速度可为零、不能为负。

兼容读取旧顶层 `AbsoluteVelocity` 作为 `Absolute.Velocity` 的缺省来源，新子项非空值优先且不受字段顺序影响。读取不重写文件，显式保存只写新结构；原 CLR 速度属性保留兼容。35 个源文件与未被修改的开发运行配置已更新，其他参数保持原值，不自动下发设备。

## 速度运动参数子项

增加独立 `Velocity` 子项，包含 `Velocity`（运行速度）、`StartVelocity`（启动速度）、`StopVelocity`（停止速度）、`Acceleration`（加速度）、`Deceleration`（减速度）、`AccelerationJerk`（加速段变加速度）、`DecelerationJerk`（减速段变加速度）。与 Relative、Absolute 复用公共参数定义，各自独立保存，原 JogVelocity 保留，不将 Jog 或其他运动速度当作速度运动的默认值。

新建时七项采用本文默认曲线，仍允许显式 `null`（未配置），运行速度、加速度和减速度配置后须大于零，启动/停止速度及两段变加速度不能为负。旧文件缺少该子项时按未配置读取，不重写现场文件；显式空子项或非法值报错，不覆盖原文件。35 个源文件和未被修改的开发运行配置已更新。仅增加持久化参数，不自动下发或切换运动模式。

## 速度文件按轴名称命名

文件名改为 `<AxisName>Speed.json`，例如 `Elevator_ZSpeed.json`、`FrameTransfer_YSpeed.json`、`AngleCorrectionPusherSpeed.json`，目录仍为 `Config/Machine/AxisSpeed`。`GetConfigPath` 参数改为轴名称字符串，加载和保存使用该路径，并校验文件中的轴编号与名称。

新名称文件优先；仅存在 `Axis编号Speed.json` 旧文件时，先读取并校验，再保存到新名称文件，旧文件保留作为备份。新文件损坏不回退使用旧文件。同名目标属于其他轴时拒绝覆盖；轴清单的名称须唯一（忽略大小写），不得包含文件名非法字符，不做字符替换。以后修改轴名称时须同步重命名对应速度文件，服务不扫描或删除其他名称文件。

当前 35 个源配置及 Debug 对应速度文件已原样重命名，参数内容不变。原有字段结构兼容读取规则不变；编号旧文件首次加载会创建新名称文件，读取现有新名称文件不会改写它。此变更不下发设备。

## 轴速度默认值

新建轴速度配置时，相对运动、绝对运动和速度运动统一使用以下默认曲线：

| 参数 | 默认值 |
| --- | ---: |
| 运行速度 | 100 |
| 启动速度 | 0 |
| 停止速度 | 0 |
| 加速度 | 10000 |
| 减速度 | 10000 |
| 加速段变加速度 | 1000000 |
| 减速段变加速度 | 1000000 |

回原搜索速度为 100、爬行速度为 10、加速度为 10000、变加速度为 1000000；Jog 速度为 100。回原模式、回原偏移、回原后清除坐标标志保持未配置。单位沿用各轴现场标定，本次不进行单位换算或下发设备。

当前 35 个源文件及 Debug 对应速度文件中未配置的速度数值已补齐，已有数值保留。默认值仅用于缺失文件的新建，既有文件的自定义数值或显式 null 不会在每次加载时被覆盖；用户仍可在维护页面清空字段保存为未配置。

## 运控页面布局调整

轴控制与 IO 控制页移除顶部控制卡连接面板（Simulation、连接状态、连接/断开/刷新/急停按钮，以及该区域的仿真、忙碌、急停和状态未确认提示）。轴参数、轴操作、IO 表格与底部反馈保持原有功能，内容区域向上扩展。移除未使用的共享连接模板，不改变后台连接、权限、急停或状态确认逻辑，不自动连接设备。

## IO 群组选择与全局搜索

IO 控制页顶部增加群组选择与实时搜索，输入/输出两侧同时筛选。群组来自输入与输出配置的 Group，默认全部群组，空分组显示“未分组”；同名群组忽略大小写合并。无搜索词时按群组显示，有非空搜索词时跨所有群组按编号、名称、描述、分组或线标进行包含匹配，不区分大小写并忽略搜索词首尾空格。

清空搜索恢复当前群组；搜索中切换群组不会限制搜索结果，清空后使用新选群组。顶部显示输入/输出匹配数量，无匹配时提供调整条件提示。筛选不写文件、不改变点位状态或下发指令，被隐藏的输出不能保留为可操作目标。状态更新保留搜索词和群组，配置刷新后已删除的群组回到全部。
