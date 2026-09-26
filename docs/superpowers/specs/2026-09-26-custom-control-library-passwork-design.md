# 自定义控件库与 Passwork 密码控件设计规格

- 日期：2026-09-26
- 状态：待评审
- 范围：新增 `WpfControlLibrary` 项目，建立特殊控件统一来源，并以 `Passwork` 替换登录页现有密码输入控件

## 1. 背景与目标

当前 WPF 主项目 `Main` 直接在页面中使用原生 `PasswordBox`，并通过 `Main/Behaviors/PasswordBoxAssistant.cs` 实现密码绑定。该方式造成以下问题：

- 页面特殊控件的实现分散在主项目中，没有统一的复用边界。
- 密码显示/隐藏能力无法复用于后续页面。
- 主项目同时承担页面、视图模型、业务服务和控件行为，职责边界不够清晰。

本次改动的目标：

1. 新增独立项目 `WpfControlLibrary`。
2. 将可复用的特殊控件统一放入 `WpfControlLibrary`。
3. 在控件库中新增自定义控件 `Passwork`。
4. 登录界面通过 `UI:Passwork` 使用该控件。
5. 删除主项目中重复的密码框绑定行为和样式。
6. 保持现有登录 ViewModel、认证流程和工业灰主题不变。

## 2. 非目标

- 不改变现有演示账号 `admin / 123456`。
- 不引入新的第三方 UI 库或 MVVM 框架。
- 不迁移与特殊控件无关的页面布局、业务服务或视图模型。
- 不实现密码强度校验、加密存储或服务端认证；这些属于后续认证能力，不属于本次控件库边界。
- 不改动 `MainWindow` 的业务内容。

## 3. 架构

### 3.1 项目结构

```text
AutomationControlSystem/
├── Main/
│   ├── Views/
│   │   └── LoginView.xaml
│   └── Main.csproj
├── WpfControlLibrary/
│   ├── Controls/
│   │   └── Passwork.cs
│   ├── Themes/
│   │   └── Generic.xaml
│   ├── AssemblyInfo.cs
│   └── WpfControlLibrary.csproj
├── Main.Tests/
│   ├── LoginViewModelTests.cs
│   ├── MainViewModelTests.cs
│   ├── PassworkTests.cs
│   ├── StaTestRunner.cs
└── AutomationControlSystem.slnx
```

### 3.2 依赖方向
```text
Main ───────────────► WpfControlLibrary
Main.Tests ─────────► Main
Main.Tests ─────────► WpfControlLibrary
```

约束：

- `Main` 可以引用 `WpfControlLibrary`。
- 所有测试统一放在 `Main.Tests`，不再建立第二个测试项目。
- `WpfControlLibrary` 不得引用 `Main`。
- `WpfControlLibrary` 不得直接依赖主项目资源字典。
- 控件库同时提供可直接使用的默认视觉样式；主项目可以通过控件属性传入工业灰主题资源。
- 后续新增特殊控件时，默认放入 `WpfControlLibrary`，页面只负责组合和绑定。

### 3.3 项目配置

`WpfControlLibrary` 使用：

- `TargetFramework`: `net10.0-windows`
- `UseWPF`: `true`
- `Nullable`: `enable`
- `ImplicitUsings`: `enable`
- 输出类型：默认类库

`Main.csproj` 增加对 `WpfControlLibrary` 的项目引用。解决方案文件加入新项目。

## 4. `Passwork` 控件设计

### 4.1 控件定位

`Passwork` 是一个真正的 WPF 自定义 `Control`，不是页面内的局部 `UserControl` 或复制的 `PasswordBox`。控件负责：

- 在隐藏模式下使用 `PasswordBox` 显示掩码字符。
- 在显示模式下使用 `TextBox` 显示明文密码。
- 在两种模式之间同步密码内容。
- 提供显示/隐藏切换按钮。
- 保持 ViewModel 绑定简洁。

### 4.2 命名空间与 XAML 调用

控件类命名空间：

```csharp
WpfControlLibrary.Controls.Passwork
```

登录页 XAML 声明：

```xml
xmlns:UI="clr-namespace:WpfControlLibrary.Controls;assembly=WpfControlLibrary"
```

使用方式：

```xml
<UI:Passwork Password="{Binding Password, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}" />
```

显示/隐藏状态默认由控件内部维护；只有页面需要读取或控制该状态时，才额外绑定 `IsPasswordVisible`。

### 4.3 公开 API

| 成员 | 类型 | 默认值 | 行为 |
|---|---|---|---|
| `Password` | `string` | `string.Empty` | 双向绑定密码值；用户输入和显示/隐藏切换都会同步 |
| `IsPasswordVisible` | `bool` | `false` | `false` 显示掩码，`true` 显示明文 |
| `PasswordChanged` | `event` | 无 | 密码变化后触发；事件不携带明文密码参数 |
| `CornerRadius` | `CornerRadius` | `4` | 控件外框圆角 |
| `AccentBrush` | `Brush` | 中性强调色 | 焦点和切换按钮的强调色 |
| `Watermark` | `string` | `string.Empty` | 可选输入提示文字 |

标准 `Control` 属性继续适用于主题适配：

- `Background`
- `Foreground`
- `BorderBrush`
- `BorderThickness`
- `Padding`
- `FontFamily`
- `FontSize`

### 4.4 内部模板结构

`Themes/Generic.xaml` 中定义默认控件模板：

```text
┌──────────────────────────────────────────────┐
│  PasswordBox / TextBox                 [显示] │
│  掩码或明文输入区                       切换按钮 │
└──────────────────────────────────────────────┘
```

模板组成：

- 外层 `Border`：负责背景、边框、圆角、焦点态和禁用态。
- `PasswordBox`：隐藏态输入控件。
- `TextBox`：显示态输入控件。
- `ToggleButton`：切换 `IsPasswordVisible`。
- `Watermark` 文本：输入为空时可显示提示。

### 4.5 行为规则

1. 用户输入隐藏态时，`PasswordBox.Password` 更新 `Passwork.Password`。
2. 用户输入显示态时，`TextBox.Text` 更新 `Passwork.Password`。
3. 切换模式时，两个内部输入框同步当前密码值。
4. 外部修改 `Password` 时，内部输入框同步更新。
5. 外部设置 `IsPasswordVisible` 时，切换按钮和输入框状态保持同步。
6. 禁止因内部同步产生递归更新或重复触发 `PasswordChanged`。
7. `Password` 为空字符串时，显示 Watermark；非空时不显示。
8. 控件不支持直接记录、输出或持久化密码。

### 4.6 可访问性与键盘行为

- `PasswordBox` 和 `TextBox` 均提供可访问名称 `密码`。
- 显示/隐藏按钮提供可访问名称：
  - 隐藏态：`显示密码`
  - 显示态：`隐藏密码`
- 显示/隐藏按钮支持 Tab 聚焦、空格键和 Enter 键激活。
- 焦点边框必须清晰可见，不能仅通过颜色变化表达状态。
- 焦点从内部输入框切换到按钮时，不应清空密码。
- 禁用状态下，输入框和切换按钮均不可操作，视觉上保持可辨认。

### 4.7 主题适配

控件库提供中性默认视觉值，保证脱离 `Main` 项目后仍可显示。主项目通过属性或局部样式传入工业灰主题：

- `Background`: `SurfaceRaisedBrush`
- `Foreground`: `TextPrimaryBrush`
- `BorderBrush`: `BorderBrush`
- `AccentBrush`: `AccentBrush`

控件库不得静态引用 `Main/Resources/IndustrialTheme.xaml`，避免形成反向依赖。

## 5. 登录页迁移

`LoginView.xaml` 做以下替换：

- 删除 `xmlns:behaviors="clr-namespace:Main.Behaviors"`。
- 增加 `xmlns:UI="clr-namespace:WpfControlLibrary.Controls;assembly=WpfControlLibrary"`。
- 将当前 `<PasswordBox ... behaviors:PasswordBoxAssistant.BoundPassword=... />` 替换为 `<UI:Passwork ... />`。
- 保留 `Password` 到 `LoginViewModel.Password` 的双向绑定。
- 保留登录命令、错误提示、演示账号和工业灰布局。

`Main` 项目删除：

- `Behaviors/PasswordBoxAssistant.cs`
- `IndustrialTheme.xaml` 中仅供原生 `PasswordBox` 使用的样式

`LoginViewModel` 保持不变；密码显示/隐藏状态默认由控件内部维护。

## 6. 测试与验证

### 6.1 控件行为测试

新增控件库测试，至少覆盖：

1. `Password` 属性默认值为空字符串。
2. 设置 `Password` 后，读取值保持一致。
3. `IsPasswordVisible` 默认值为 `false`。
4. 切换 `IsPasswordVisible` 后，属性值正确更新。
5. 密码变化不会因为内部显示/隐藏同步产生递归更新。

### 6.2 现有测试

保留并运行以下测试：

- 有效账号触发登录成功。
- 无效账号显示通用错误并清空密码。
- 空账号或空密码显示必填错误。
- 主 ViewModel 使用用户名生成欢迎信息。

### 6.3 构建与检查

完成实现后执行：

```powershell
dotnet build AutomationControlSystem.slnx
dotnet test AutomationControlSystem.slnx
```

验收标准：

- 解决方案构建成功，无警告、无错误。
- 所有现有测试和新增控件测试通过。
- 登录页通过 `UI:Passwork` 编译和运行。
- 输入密码后可切换显示/隐藏，密码值仍能正确传入 `LoginViewModel`。
- `Main` 项目中不再保留 `PasswordBoxAssistant` 和原生密码框特殊样式。
- 静态设计审计无新增阻断问题。

## 7. 风险与处理

| 风险 | 处理方式 |
|---|---|
| `PasswordBox` 与 `TextBox` 双向同步导致递归更新 | 使用内部同步标记，只在用户输入或外部属性变化时更新，不同步时避免重复事件 |
| 显示明文带来的安全暴露 | 只由用户主动切换显示；控件不记录、不输出、不持久化密码 |
| 控件库与主项目主题耦合 | 控件只使用标准属性和 `AccentBrush`，主项目传入主题资源 |
| 现有登录绑定被替换后失效 | 保留 `LoginViewModel.Password` API，使用现有登录测试回归验证 |
| `Passwork` 拼写与常规 `Password` 不一致 | 按用户指定保留 `Passwork`，文档和 XAML 命名统一使用该名称 |

## 8. 验收清单

- [ ] `WpfControlLibrary` 项目已创建并加入解决方案。
- [ ] `Main` 已引用 `WpfControlLibrary`。
- [ ] `Passwork` 自定义控件已实现。
- [ ] `LoginView.xaml` 已使用 `UI:Passwork`。
- [ ] 密码显示/隐藏行为可用。
- [ ] 原 `PasswordBoxAssistant` 已移除。
- [ ] 现有登录 ViewModel 行为未回归。
- [ ] 控件行为测试和现有测试全部通过。
- [ ] 完整解决方案构建通过，且没有新增警告或错误。


