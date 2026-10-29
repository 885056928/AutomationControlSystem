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

MessageDialogService.CreateBusyWindow(message, title, owner, showProgress: true) 创建复用统一控件的独立等待窗口，调用方在 UI 调度回调内使用 ShowDialog 并按 ViewModel 的真实状态关闭；工厂本身不启动计时或执行设备业务。Main 的进度窗口使用此入口；完成窗口改用 CreateTimedInformationWindow，旧窗口的 ShowDialog 返回后才允许打开新窗口。三秒时间由 TimedMessageDialog 从实际显示时开始计时，关闭后通知 ViewModel 结束提示等待，退出时关闭活动窗口并取消等待。

一般业务等待窗口可设置 showProgress: false 隐藏进度条，IsBusy 仍阻止手动关闭。Main 的复位完成提示不再使用业务等待模式，而使用有关闭按钮的 TimedMessageDialog。


## 定时信息弹窗

新增 `Controls.TimedMessageDialog`，继承并复用 `MessageDialog` 的圆角外观、主题、焦点管理和信息显示，默认显示 3 秒。`AutoCloseDelay` 为大于零的 `TimeSpan`，可按需设置显示时长；用户可点击“关闭”、按 Enter 或 Escape 提前关闭。自动关闭不执行业务确认命令。

页面使用示例（放在根 Grid 最后，按页面需要跨行/列）：

```xml
<UI:TimedMessageDialog
    IsOpen="{Binding IsNoticeOpen, Mode=TwoWay}"
    Title="提示"
    Message="参数已保存。"
    AutoCloseDelay="0:0:3" />
```

独立窗口入口在 UI 线程调用：

```csharp
MessageDialogService.ShowTimedInformation(
    "参数已保存。", TimeSpan.FromSeconds(3), "提示", "关闭", owner: this);
```

控件加载且打开后才开始计时；手动关闭、自动关闭或卸载时停止 DispatcherTimer，不创建后台线程。重新打开/重新加载，以及显示期间修改 AutoCloseDelay，均重新使用完整时长。`Closed` 事件在 IsOpen 从 true 变为 false 时触发一次，可用于页面的收尾处理。独立窗口正常关闭及所属窗口退出也会清理计时，不修改设备或保存业务。

需要由视图跟踪独立窗口时，可调用 `CreateTimedInformationWindow(message, autoCloseDelay, title, closeText, owner)` 再 `ShowDialog()`。窗口工厂自动连接控件关闭和窗口关闭，并在原生窗口关闭时清理计时。Main 的完成窗口通过 Closed 通知 MainViewModel.DismissResetCompletion，不再由 ViewModel 另外计时；手动关闭可立即恢复操作，回零过程中调用此通知不影响设备流程。
