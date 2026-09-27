# UX-CONTRACT.md

## Scope
Login and application entry only.

## Canonical states
- Idle: username and password are editable; primary action is available.
- Invalid: generic inline error appears; username is preserved; password is cleared.
- Success: login view closes after the main window is shown.
- Window close before success: the application exits.

## Validation and feedback
- Empty username or password: `请输入用户名和密码。`
- Invalid credentials: `用户名或密码不正确。`
- Never use native alert/confirm dialogs.
- Errors use inline text and do not replace the user's username.

## Navigation
- Startup destination: `Windows/Views/LoginView.xaml`.
- Success destination: `Windows/Views/MainWindow.xaml`.
- Login ViewModel never references WPF windows; the view translates a successful authentication event into navigation.

## Accessibility
- Visible labels for both inputs.
- Logical tab order and visible focus.
- Enter invokes the login action.
- Validation message is exposed to accessibility APIs where supported.

## Theme ownership
- Visual tokens and rationale: `DESIGN.md`.
- Runtime resource dictionary: `Main/Resources/IndustrialTheme.xaml`.


## 特殊控件所有权
- 密码输入：UI:Passwork。
- 密码显示/隐藏由控件内部维护。
- 登录页不得直接使用原生 PasswordBox。

## 语言与本地化
- 默认语言：zh-CN。
- 支持语言：zh-CN、en-US。
- 登录页和主界面提供语言切换。
- 页面文本使用动态资源，切换后立即更新。
- 语言资源统一存放在 Language 项目。

## 主界面壳层
- 主界面初始状态为最大化。
- 顶部栏包含图标、标题、登录状态、语言切换、主题切换和窗口控制按钮。
- 中间区域用于业务工作区。
- 底部状态栏显示软件版本和当前时间，时间每秒刷新。
- 支持暗色和亮色两套工业主题。

## 用户与数据库
- 用户数据存储在本地 SQLite 数据库。
- 初始用户：管理员（admin）、工程师（engineer）、操作员（operator）。
- 初始密码统一为 123456，数据库中仅保存加盐哈希。
- 登录页通过用户选择框选择启用用户，再输入密码登录。
- 用户管理页面支持新增、修改、启用/禁用和删除用户。
- 当前登录用户不能删除自己，系统至少保留一个用户。

## 重新登录
- 主界面顶部提供重新登录按钮。
- 点击后先显示新的登录页，再关闭当前主窗口。
- 重新登录复用同一 SQLite 用户服务。

## 软件配置
- 配置文件：Config/App/SystemConfig。
- 存储当前语言、主题、软件版本和设备代码。
- 启动时读取并应用语言和主题。
- 用户切换语言或主题后自动回写配置。

## 主界面导航
- 中间区域由一级菜单、页面容器、二级菜单和右侧功能区组成。
- 点击一级菜单后，底部二级菜单切换到对应的菜单集合。
- 一级菜单切换时默认选中新的第一个二级菜单。
- 点击二级菜单后，中间页面容器显示对应页面。

## 项目分层
- `Common`：公共模型、SQLite 数据层、服务和 MVVM 基础。
- `Pages`：容器页面和页面 ViewModel。
- `Windows`：窗口界面和窗口 ViewModel。
- `Main`：程序启动、启动参数、配置加载和窗口协调。
- 依赖方向必须保持为 `Common → Pages/Windows → Main`，下层不得反向引用 Main。
