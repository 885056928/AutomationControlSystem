# Windows

用于存放非核心窗口和窗口级辅助类。

## 边界

- 主窗口 `MainWindow` 和登录窗口 `LoginView` 存放在 `Main` 项目。
- 本项目管理辅助窗口、弹窗、工具窗口及其窗口相关类。
- 窗口项目可以引用 `Common`、`Pages`、`Language`、`WpfControlLibrary` 和批次配置所需的 `BasicConfig`。
- 窗口项目不得反向引用 `Main`。

## 批次管理

- `Views/BatchManagementWindow.xaml` 及后台代码：批次管理圆角窗口。
- `ViewModels/BatchManagementViewModel.cs`：批次编号读取、权限检查与新建批次保存。
- Main 通过 Windows 项目引用打开窗口，保存后刷新主界面编号；Windows 不引用 Main。
