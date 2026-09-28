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
- `Config/BasicConfig/DeviceParameters.json`
- `Config/RecipeConfig/Recipes.json`

测试可向配置服务注入独立 `RuntimeParameterStore`，与全局运行数据隔离。
