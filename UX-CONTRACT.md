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
- Startup destination: `Views/LoginView`.
- Success destination: `Views/MainWindow`.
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
