# RunTimeData

存放运动控制与界面之间交互的运行时数据项。

## 职责

- 定义运动控制器连接状态。
- 定义轴运行状态和整机运动快照。
- 提供线程安全的 `RuntimeDataStore`。
- 通过快照变更事件通知界面刷新。
## 设备与配方参数

`RuntimeParameterStore.Shared` 保存已生效的设备与配方快照：`Device` 和 `Recipes`。
`Models/ParameterSnapshots.cs` 使用不可变记录与 `ImmutableArray`，界面草稿不能修改这些快照。
BasicConfigService / RecipeConfigService 成功加载或完成本地保存后发布快照；Main 启动时加载本地配置以恢复快照。
窗口保存失败或取消均不提交草稿。设备和配方独立提交，配方窗口中的下拉选择不切换激活配方。

本地文件（相对于运行目录）：
- `Config/Machine/SystemConfig.json`
- `Config/Recipe/RecipeConfig1.json`

测试可向配置服务注入独立 `RuntimeParameterStore`，与全局运行数据隔离。

系统设置保存于 `Config/App/SystemConfig.json`。旧的无扩展名系统配置、
`Config/BasicConfig/DeviceParameters.json` 与 `Config/RecipeConfig/Recipes.json`
仅在对应新文件不存在时迁移；旧文件保留，新文件优先。自定义配置路径保持原行为。
配方仍使用一个 `RecipeConfig1.json` 文件保存完整配方集合及激活配方编号。

设备/配方也兼容上一版 `Config/App/Machine/SystemConfig.json` 和 `Config/App/Recipe/RecipeConfig1.json`；新文件不存在时优先从这两个路径迁移，再回退到更早的路径。

路径管理保存 `softwareConfigPath`、`machineConfigPath`、`recipeConfigPath` 和 `logDirectory`
到实际软件参数 JSON。设备/配方服务使用同一 AppConfigService 动态解析路径，迁移不改变运行参数值。
软件参数迁移后默认 `Config/App/SystemConfig.json` 作为启动定位文件保留；不要删除该定位文件。

## 轴限位与原点信号

AxisRuntimeState 增加 PositiveLimit、NegativeLimit 和 OriginSignal 三个可空布尔字段；null 代表驱动未提供信号，不能当作 OFF。OriginSignal 为原点传感器状态，IsHomed 仍表示回零完成；界面在未连接或状态未确认时不展示过期信号。

## 连接身份

轴与数字 IO 运行状态增加可选 ControllerId，轴增加可空 AxisNo，记录连接时的身份与实际轴号；配置页面刷新后可拒绝旧连接与新配置的错误匹配。旧驱动未提供时保留兼容的空值；这些字段属于内存运行快照，不更改配置持久化格式。
