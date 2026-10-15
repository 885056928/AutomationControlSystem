# Common

面向整个解决方案的公共类库。

## 职责

- `Data`：SQLite 数据库初始化和仓储。Main 默认数据库为程序目录下的 `Sqlite.db`；显式指定数据库路径时使用传入路径。
- `Models`：跨项目使用的数据模型。
- `Services`：用户认证、用户管理和应用配置服务。
- `Security`：密码哈希等安全工具。
- `Mvvm`：`ObservableObject`、`RelayCommand` 等 MVVM 基础设施。
- `Extensions`、`Helpers`、`Utilities`：后续通用扩展和工具。

## 边界

- 不包含 WPF 窗口、页面或具体页面 ViewModel。
- 不引用 `Main`、`Pages`、`Windows` 或 `WpfControlLibrary`。
- 不放置只服务于单个页面的逻辑。
- 任何公共 API 都需要保持稳定、可测试，并避免引入界面状态。
