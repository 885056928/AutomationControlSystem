# BasicConfig

设备基础参数配置项目。

## 职责

- 定义设备参数模型和参数类型。
- 管理设备参数默认值、加载、保存、重置和增删改。
- 将配置持久化为 JSON 文件。

## 默认文件

`Config/Machine/SystemConfig.json`
## 显示窗口

- Views/DeviceParametersWindow.xaml：只读显示设备基础参数。

## 追溯编号

设备信息页支持编辑批次编号 `BatchNumber`、晶圆编号 `WaferNumber` 和编带编号 `TapeNumber`。编号以字符串参数保存到 `Config/Machine/SystemConfig.json` 的 `parameters` 集合，默认空值；旧配置缺少字段时自动补齐，已有参数保持原值。保存成功后发布运行快照并更新主界面，取消丢弃草稿。

## IO 本地配置

`IoPointConfiguration` 包含 `ControllerId`、`ID`、`Name`、`Description`、`Group`、`Tube`、`Reverse`、`IsEnable` 八个 JSON 字段。输入文件为 `Config/Machine/InputConfig.json`，输出文件为 `Config/Machine/OutputConfig.json`，均使用点位数组；两个标记使用 JSON 布尔值。`IoConfigService` 提供分别加载/保存方法，复用现有原子 JSON 保存机制。Main 启动时创建缺失文件，已有文件及构建时的现场配置不被默认值覆盖。

按本次用户指定归属，`I0000.00 / DI_StartButton` 示例位于输出文件，`Q0000.00 / DO_StartButtonLight` 示例位于输入文件；配置方向由文件区分。源文件位于 `Main/Config/Machine`。

## 轴本地配置

`AxisConfiguration` 包含 `ControllerId`（字符串）、`AxisNo`（整数）、`AxisName`、`Description`、`Group`、`Type` 六个 JSON 字段，配置列表保存在程序目录 `Config/Machine/AxisConfig.json`。默认示例为轴 0、X、X方向移动轴、Main、EtelAxis。`AxisConfigService.Load/Save` 复用现有 JSON 持久化机制；Main 启动时仅创建缺失文件，已有或损坏的文件不被默认配置覆盖，构建和发布也不覆盖现场文件。轴类型保留字符串，目前作为参数保存，不自动创建或连接驱动。

## 现场轴清单

`Main/Config/Machine/AxisConfig.json` 已导入 XML 中的 35 个现场轴（编号 0–34），替换默认 X 轴示例。`AxisNo`、`AxisName`、`Description`、`Group` 对应 XML 的 BasicInfo 字段，`Type` 取 Axis.Instance 中的类名，均为 `AxisYK_Ethercat`。保留原顺序和原始描述文本，Main Debug 运行目录同步相同数据；Tool 轴配置页点击加载即可查看。当前模型在上述五个字段之外增加 `ControllerId` 控制器标识，附件中的硬件、行程和其他运动参数未导入。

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

AxisSpeedConfigService.Load 的 readOnly 参数供维护页面浏览使用：为 true 时读取已有文件或返回未配置默认值，不创建、迁移或改写文件；既有调用默认仍使用原来的启动补齐与迁移行为。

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

## 控制器标识 ControllerId

轴配置 `AxisConfig.json`、输入 IO `InputConfig.json` 和输出 IO `OutputConfig.json` 均增加字符串字段 `ControllerId`，默认空字符串表示未指定控制器。现有 35 个轴、160 个输入点位和 128 个输出点位的 `ControllerId` 统一设置为 `"YK_Ethercat"`，Main Debug 对应运行文件同步更新，其他参数值保留。旧文件缺少字段时兼容为空字符串，只读加载不改写文件，显式保存时写入 `ControllerId`。

Tool 的轴配置与 IO 配置增加控制器标识列、草稿输入框和搜索匹配。新增、修改、取消、删除其他记录时保持控制器标识完整，不影响未编辑记录。字段目前作为配置标识保存，尚未用于多控制器路由，不改变原有编号唯一性规则。
