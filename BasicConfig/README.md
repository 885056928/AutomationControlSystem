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
