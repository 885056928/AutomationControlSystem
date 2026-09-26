# Common

面向整个解决方案的公共类库。

## 职责

- `Extensions`：通用扩展方法。
- `Helpers`：无业务状态的辅助逻辑。
- `Utilities`：可复用的工具类。

## 边界

- 不包含 WPF 控件、窗口或视图模型。
- 不引用 `Main`、`WpfControlLibrary` 或具体业务项目。
- 不放置只服务于单个页面的逻辑。
- 任何公共 API 都需要保持稳定、可测试，并避免引入业务状态。
