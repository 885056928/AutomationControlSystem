# Windows

用于存放非核心窗口和窗口级辅助类。

## 边界

- 主窗口 `MainWindow` 和登录窗口 `LoginView` 存放在 `Main` 项目。
- 本项目管理辅助窗口、弹窗、工具窗口及其窗口相关类。
- 窗口项目可以引用 `Common`、`Pages`、`Language` 和 `WpfControlLibrary`。
- 窗口项目不得反向引用 `Main`。
