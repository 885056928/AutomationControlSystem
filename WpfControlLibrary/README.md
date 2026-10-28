# WpfControlLibrary

工业主题与 WPF 共用控件库。

## 消息弹窗

`Controls.MessageDialog` 支持 `Information`、`Error`、`Confirmation` 三种类型，通过 `IsOpen` 显示。可设置 `Title`、`Message`、`ConfirmText`、`CancelText`、`ShowCancelButton`；通过 `ConfirmCommand`、`CancelCommand` 复用现有 ViewModel 命令，也提供 `Confirmed`、`Cancelled` 事件。绑定命令时由业务状态关闭窗口，控件不替代保存/权限/设备操作逻辑。

在页面根 Grid 最后放置弹窗并跨越所有行/列，以覆盖背景；`IsOpen` 可单向绑定只读确认状态，确认/取消命令负责改变状态。所有长消息内部滚动，取消默认聚焦，Tab 循环、Escape 取消，关闭恢复焦点并解除窗口输入拦截。没有取消项时默认确认按钮，Enter 或 Escape 可关闭提示。

在 UI 线程显示独立窗口：

```csharp
MessageDialogService.ShowInformation("参数已保存。", "提示", "知道了", owner);
MessageDialogService.ShowError("配置文件不可读，请检查路径。", "加载失败", "关闭", owner);
bool accepted = MessageDialogService.Confirm("是否继续？", "操作确认", "继续", "返回", owner);
```

仅确认返回 true；取消、Escape 或关闭返回 false。未指定 owner 时选择当前应用活动窗口，没有窗口时居中显示。独立窗口与页内提示复用同一控件，不调用系统 MessageBox。主题沿用当前动态资源，缺失时回退到库内工业暗色主题；默认按钮及标题支持 Language 中英文资源。参数编辑窗、文件选择器和内联校验不由此组件代替。

`MessageDialogService.Choose` 提供是/否/取消三项选择，分别返回 `MessageDialogResult.Yes`、`No`、`Cancel`，关闭或 Escape 返回取消。三项文字均可设置；页内控件通过 `ShowNoButton`、`NoText`、`NoCommand` 和 `Declined` 事件扩展否选项，原有确认/取消弹窗不变。

## 运控表格样式

`Themes/MotionTable.xaml` 提供 `MotionConfigTable` / `MotionConfigCellText` 及表头、单元格样式，沿用 Main 原运控表格的主题颜色、只读行为和虚拟化。Main 的 MotionControlStyles 与优易控工具 IO 页共同引用，避免工具依赖 Pages 或重复实现表格外观。

## 业务等待弹窗

MessageDialog.IsBusy 默认为 false；设置 true 时显示主题色不确定进度条，隐藏确认/否/取消按钮，拦截 Enter、Escape 和按钮关闭，由绑定的 IsOpen 在业务完成或失败后关闭。等待模式将焦点留在弹窗自身，关闭后恢复来源；异步命令仍暂时禁用来源按钮时，等下一次界面空闲再恢复焦点。Main 整机复位以 IsResetting 单向绑定 IsOpen，显示“正在复位…”，复用现有圆角、边框、主题及背景输入拦截行为。

连续弹窗切换时，后一个 MessageDialog 可通过 FocusReturnTarget 指定最终恢复焦点的来源控件，避免打开前焦点指向已经关闭的等待弹窗。未设置时沿用原有焦点恢复方式。Main 的复位提示现在使用两个独立窗口，窗口关闭后由主视图恢复整机复位按钮焦点。

MessageDialogService.CreateBusyWindow(message, title, owner, showProgress: true) 创建复用统一控件的独立等待窗口，调用方在 UI 调度回调内使用 ShowDialog 并按 ViewModel 的真实状态关闭；工厂本身不启动计时或执行设备业务。Main 分别创建进度和完成窗口，旧窗口的 ShowDialog 返回后才允许打开新窗口；三秒显示时间沿用原 ViewModel，退出时关闭活动窗口并取消等待。

完成提示窗口使用 showProgress: false（对应 MessageDialog.ShowBusyProgress = false），只显示完成信息，不再显示进度条；IsBusy 仍阻止确认或 Escape 提前关闭，自动关闭由业务状态控制。
