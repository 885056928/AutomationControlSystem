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

`IoPointConfiguration` 包含 `ID`、`Name`、`Description`、`Group`、`Tube`、`Reverse`、`IsEnable` 七个 JSON 字段。输入文件为 `Config/Machine/InputConfig.json`，输出文件为 `Config/Machine/OutputConfig.json`，均使用点位数组；两个标记使用 JSON 布尔值。`IoConfigService` 提供分别加载/保存方法，复用现有原子 JSON 保存机制。Main 启动时创建缺失文件，已有文件及构建时的现场配置不被默认值覆盖。

按本次用户指定归属，`I0000.00 / DI_StartButton` 示例位于输出文件，`Q0000.00 / DO_StartButtonLight` 示例位于输入文件；配置方向由文件区分。源文件位于 `Main/Config/Machine`。

## 轴本地配置

`AxisConfiguration` 包含 `AxisNo`（整数）、`AxisName`、`Description`、`Group`、`Type` 五个 JSON 字段，配置列表保存在程序目录 `Config/Machine/AxisConfig.json`。默认示例为轴 0、X、X方向移动轴、Main、EtelAxis。`AxisConfigService.Load/Save` 复用现有 JSON 持久化机制；Main 启动时仅创建缺失文件，已有或损坏的文件不被默认配置覆盖，构建和发布也不覆盖现场文件。轴类型保留字符串，目前作为参数保存，不自动创建或连接驱动。

## 现场轴清单

`Main/Config/Machine/AxisConfig.json` 已导入 XML 中的 35 个现场轴（编号 0–34），替换默认 X 轴示例。`AxisNo`、`AxisName`、`Description`、`Group` 对应 XML 的 BasicInfo 字段，`Type` 取 Axis.Instance 中的类名，均为 `AxisYK_Ethercat`。保留原顺序和原始描述文本，Main Debug 运行目录同步相同数据；Tool 轴配置页点击加载即可查看。当前模型仅保存上述五个字段，附件中的硬件、行程和其他运动参数未导入。
