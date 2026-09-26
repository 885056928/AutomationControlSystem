# WpfControlLibrary 与 Passwork 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 新增 `WpfControlLibrary` 项目，实现带显示/隐藏能力的 `Passwork` 自定义控件，并把登录页替换为 `UI:Passwork`。

**Architecture:** 控件库作为特殊控件的统一所有者，`Main` 单向引用控件库。`Passwork` 使用 WPF 自定义 `Control` 和 `Themes/Generic.xaml`，内部同步 `PasswordBox` 与明文 `TextBox`；登录 ViewModel 和认证流程保持不变。

**Tech Stack:** C#、.NET 10、WPF、xUnit、Microsoft.NET.Test.Sdk，无第三方 UI/MVVM 库。

**Spec:** `docs/superpowers/specs/2026-09-26-custom-control-library-passwork-design.md`

## Global Constraints

- 控件名称严格为 `Passwork`，命名空间严格为 `WpfControlLibrary.Controls`。
- XAML 调用命名空间严格为 `xmlns:UI="clr-namespace:WpfControlLibrary.Controls;assembly=WpfControlLibrary"`。
- `WpfControlLibrary` 目标框架为 `net10.0-windows`，启用 `UseWPF`、`Nullable`、`ImplicitUsings`。
- `Main` 可以引用 `WpfControlLibrary`；`WpfControlLibrary` 不得引用 `Main`。
- `Password` 属性默认值为 `string.Empty`，必须支持 `Mode=TwoWay` 和 `UpdateSourceTrigger=PropertyChanged`。
- `IsPasswordVisible` 默认值为 `false`，`false` 显示掩码，`true` 显示明文。
- `PasswordChanged` 事件不携带明文密码参数。
- 保持演示账号 `admin / 123456`、工业灰主题和现有登录 ViewModel 行为不变。
- 删除 `Main/Behaviors/PasswordBoxAssistant.cs`，页面不得再直接使用原生 `PasswordBox`。
- 每个任务结束前运行对应测试和完整构建，输出必须无新增警告、无新增错误。

## Review Focus

1. 空密码或仅空格输入时，控件应稳定显示 Watermark，并且不能产生递归或重复事件。
2. 外部修改绑定源 `Password` 时，两个内部输入框都应同步，且绑定不能被内部赋值断开。
3. 快速连续切换显示/隐藏时，密码值、切换按钮状态和焦点不能丢失或错位。
4. 用户切换显示/隐藏后，内部输入框的键盘焦点和可访问名称必须继续可用。
5. 密码包含中文、空格、特殊字符或较长文本时，显示/隐藏同步不能截断或改变内容。

---

### Task 1: 创建控件库和测试项目骨架

**Files:**
- Create: `WpfControlLibrary/WpfControlLibrary.csproj`
- Create: `WpfControlLibrary/AssemblyInfo.cs`
- Create: `WpfControlLibrary.Tests/WpfControlLibrary.Tests.csproj`
- Modify: `AutomationControlSystem.slnx`
- Modify: `Main/Main.csproj`

**Interfaces:**
- Consumes: 无
- Produces: 可被 `Main` 和 `WpfControlLibrary.Tests` 引用的 `WpfControlLibrary` 项目；控件命名空间预留为 `WpfControlLibrary.Controls`

- [ ] **Step 1: 创建控件库项目文件**

写入 `WpfControlLibrary/WpfControlLibrary.csproj`：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
```

创建 `WpfControlLibrary/AssemblyInfo.cs`：

```csharp
using System.Windows;

[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,
    ResourceDictionaryLocation.SourceAssembly)]
```

- [ ] **Step 2: 创建测试项目并引用控件库**

创建 `WpfControlLibrary.Tests/WpfControlLibrary.Tests.csproj`，目标框架为 `net10.0-windows`，启用 `UseWPF`、`Nullable`、`ImplicitUsings`，使用以下测试包版本：`coverlet.collector 6.0.4`、`Microsoft.NET.Test.Sdk 17.14.1`、`xunit 2.9.3`、`xunit.runner.visualstudio 3.1.4`，并添加：

```xml
<ProjectReference Include="..\WpfControlLibrary\WpfControlLibrary.csproj" />
```

- [ ] **Step 3: 接入解决方案和主项目**

在 `AutomationControlSystem.slnx` 增加：

```xml
<Project Path="WpfControlLibrary/WpfControlLibrary.csproj" />
<Project Path="WpfControlLibrary.Tests/WpfControlLibrary.Tests.csproj" />
```

在 `Main/Main.csproj` 增加：

```xml
<ItemGroup>
  <ProjectReference Include="..\WpfControlLibrary\WpfControlLibrary.csproj" />
</ItemGroup>
```

- [ ] **Step 4: 验证骨架**

Run:

```powershell
dotnet build AutomationControlSystem.slnx
```

Expected: 成功生成，`WpfControlLibrary` 和 `WpfControlLibrary.Tests` 均出现在输出中，且首次构建完成 NuGet 还原。

- [ ] **Step 5: 提交**

```bash
git add AutomationControlSystem.slnx Main/Main.csproj WpfControlLibrary WpfControlLibrary.Tests
git commit -m "chore: scaffold WpfControlLibrary"
```

### Task 2: 实现 Passwork 自定义控件

**Files:**
- Create: `WpfControlLibrary/Controls/Passwork.cs`
- Create: `WpfControlLibrary/Themes/Generic.xaml`
- Create: `WpfControlLibrary.Tests/StaTestRunner.cs`
- Create: `WpfControlLibrary.Tests/PassworkTests.cs`

**Interfaces:**
- Consumes: `WpfControlLibrary` 项目骨架
- Produces: `WpfControlLibrary.Controls.Passwork : Control`，包含 `Password`、`IsPasswordVisible`、`CornerRadius`、`AccentBrush`、`Watermark` 依赖属性以及 `PasswordChanged` 事件

**TDD 序列：**

- [ ] **Step 1: 编写失败测试**

在 `PassworkTests.cs` 写入以下测试，使用 STA 线程辅助器创建 WPF 控件：

```csharp
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WpfControlLibrary.Controls;

[Fact]
public async Task Constructor_UsesExpectedDefaults()
{
    await StaTestRunner.RunAsync(() =>
    {
        var control = new Passwork();
        Assert.Equal(string.Empty, control.Password);
        Assert.False(control.IsPasswordVisible);
        Assert.Equal(new CornerRadius(4), control.CornerRadius);
    });
}

[Fact]
public async Task Template_SynchronizesPasswordAndVisibility()
{
    await StaTestRunner.RunAsync(() =>
    {
        var passwordValue = "密码 123!@#A ";
        var control = new Passwork { Password = passwordValue };
        Assert.True(control.ApplyTemplate());

        var passwordBox = (PasswordBox)control.Template.FindName("PART_PasswordBox", control)!;
        var textBox = (TextBox)control.Template.FindName("PART_VisibleTextBox", control)!;
        var toggle = (ToggleButton)control.Template.FindName("PART_VisibilityToggle", control)!;

        Assert.Equal(passwordValue, passwordBox.Password);
        Assert.Equal(passwordValue, textBox.Text);

        toggle.IsChecked = true;
        toggle.IsChecked = false;
        toggle.IsChecked = true;
        Assert.True(control.IsPasswordVisible);

        passwordBox.Password = "下一段 密码";
        Assert.Equal("下一段 密码", control.Password);
        Assert.Equal("下一段 密码", textBox.Text);
    });
}

[Fact]
public async Task Toggle_ExposesAccessibleName()
{
    await StaTestRunner.RunAsync(() =>
    {
        var control = new Passwork();
        Assert.True(control.ApplyTemplate());

        var toggle = (ToggleButton)control.Template.FindName("PART_VisibilityToggle", control)!;
        control.UpdateLayout();
        Assert.Equal("显示密码", AutomationProperties.GetName(toggle));

        toggle.IsChecked = true;
        control.UpdateLayout();
        Assert.Equal("隐藏密码", AutomationProperties.GetName(toggle));
    });
}

[Fact]
public async Task PasswordChanged_FiresOnceForEachNewValue()
{
    await StaTestRunner.RunAsync(() =>
    {
        var control = new Passwork();
        var changes = 0;
        control.PasswordChanged += (_, _) => changes++;

        control.Password = " ";
        control.Password = " ";
        control.Password = "密码";

        Assert.Equal(2, changes);
    });
}
```

`StaTestRunner.RunAsync(Action)` 必须在线程 `SetApartmentState(ApartmentState.STA)` 后执行动作，并把异常传回 `Task`。

- [ ] **Step 2: 运行测试并确认失败**

Run:

```powershell
dotnet test WpfControlLibrary.Tests/WpfControlLibrary.Tests.csproj --no-restore
```

Expected: 编译失败，错误为找不到类型 `Passwork`。该失败证明测试覆盖了尚未实现的控件。

- [ ] **Step 3: 实现控件契约和同步逻辑**

创建 `WpfControlLibrary/Controls/Passwork.cs`，至少实现以下接口：

```csharp
[TemplatePart(Name = PasswordBoxPart, Type = typeof(PasswordBox))]
[TemplatePart(Name = VisibleTextBoxPart, Type = typeof(TextBox))]
[TemplatePart(Name = VisibilityTogglePart, Type = typeof(ToggleButton))]
public sealed class Passwork : Control
{
    public const string PasswordBoxPart = "PART_PasswordBox";
    public const string VisibleTextBoxPart = "PART_VisibleTextBox";
    public const string VisibilityTogglePart = "PART_VisibilityToggle";

    public static readonly DependencyProperty PasswordProperty;
    public static readonly DependencyProperty IsPasswordVisibleProperty;
    public static readonly DependencyProperty CornerRadiusProperty;
    public static readonly DependencyProperty AccentBrushProperty;
    public static readonly DependencyProperty WatermarkProperty;

    public string Password { get; set; }
    public bool IsPasswordVisible { get; set; }
    public CornerRadius CornerRadius { get; set; }
    public Brush AccentBrush { get; set; }
    public string Watermark { get; set; }

    public event EventHandler? PasswordChanged;

    public override void OnApplyTemplate();
}
```

同步规则：

1. `Password` 使用 `FrameworkPropertyMetadataOptions.BindsTwoWayByDefault`，默认值为 `string.Empty`。
2. `IsPasswordVisible` 使用 `FrameworkPropertyMetadataOptions.BindsTwoWayByDefault`，默认值为 `false`。
3. `OnApplyTemplate` 获取三个模板部件，解除旧的事件订阅，再订阅 `PasswordBox.PasswordChanged`、`TextBox.TextChanged` 和 `ToggleButton.Checked/Unchecked`。
4. 使用私有 `_isSynchronizing` 标记避免递归更新。
5. 内部输入变化时通过 `SetCurrentValue(PasswordProperty, value)` 更新绑定值，不能直接覆盖绑定表达式。
6. `PasswordChanged` 只在 `Password` 的依赖属性回调中触发，且不传递明文参数。
7. 切换显示状态时，同步两个输入框的值，并把焦点移动到当前可见输入框。

- [ ] **Step 4: 创建默认控件模板**

创建 `WpfControlLibrary/Themes/Generic.xaml`，在 `ControlTemplate` 中包含以下命名部件：

```xml
<PasswordBox x:Name="PART_PasswordBox" />
<TextBox x:Name="PART_VisibleTextBox" />
<ToggleButton x:Name="PART_VisibilityToggle"
              Content="显示"
              IsChecked="{Binding IsPasswordVisible, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}" />
```

模板必须：

- 使用 `TemplateBinding` 绑定 `Background`、`Foreground`、`BorderBrush`、`BorderThickness`、`Padding`、`FontFamily`、`FontSize`。
- 使用 `Password` 为空和 `IsKeyboardFocusWithin=false` 的组合触发器显示 Watermark。
- 在 `IsPasswordVisible=false` 时显示 `PART_PasswordBox`、隐藏 `PART_VisibleTextBox`。
- 在 `IsPasswordVisible=true` 时显示 `PART_VisibleTextBox`、隐藏 `PART_PasswordBox`。
- 在切换按钮选中时显示“隐藏”，未选中时显示“显示”。
- 为切换按钮设置可访问名称“显示密码”或“隐藏密码”，并保留键盘焦点样式。

在 `Passwork` 静态构造函数中设置：

```csharp
DefaultStyleKeyProperty.OverrideMetadata(
    typeof(Passwork),
    new FrameworkPropertyMetadata(typeof(Passwork)));
```

- [ ] **Step 5: 运行控件测试并确认通过**

Run:

```powershell
dotnet test WpfControlLibrary.Tests/WpfControlLibrary.Tests.csproj --no-restore
```

Expected: PASS，4 个测试全部通过。

- [ ] **Step 6: 运行完整构建**

Run:

```powershell
dotnet build AutomationControlSystem.slnx --no-restore
```

Expected: 成功生成，`0` 个警告、`0` 个错误。

- [ ] **Step 7: 提交**

```bash
git add WpfControlLibrary WpfControlLibrary.Tests
git commit -m "feat: add Passwork custom control"
```

### Task 3: 将登录页替换为 UI:Passwork

**Files:**
- Modify: `Main/Views/LoginView.xaml`
- Modify: `Main/Resources/IndustrialTheme.xaml`
- Delete: `Main/Behaviors/PasswordBoxAssistant.cs`
- Modify: `DESIGN.md`
- Modify: `UX-CONTRACT.md`
- Test: `Main.Tests/LoginViewModelTests.cs`

**Interfaces:**
- Consumes: `WpfControlLibrary.Controls.Passwork` 以及其 `Password`、`IsPasswordVisible` 属性
- Produces: 登录页面通过 `UI:Passwork` 完成密码输入，且不再依赖主项目内的密码绑定行为

- [ ] **Step 1: 替换登录页命名空间和控件**

在 `LoginView.xaml` 中删除：

```xml
xmlns:behaviors="clr-namespace:Main.Behaviors"
```

增加：

```xml
xmlns:UI="clr-namespace:WpfControlLibrary.Controls;assembly=WpfControlLibrary"
```

将原有 `PasswordBox` 和 `PasswordBoxAssistant.BoundPassword` 替换为：

```xml
<UI:Passwork Password="{Binding Password, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}"
             Background="{StaticResource SurfaceRaisedBrush}"
             Foreground="{StaticResource TextPrimaryBrush}"
             BorderBrush="{StaticResource BorderBrush}"
             AccentBrush="{StaticResource AccentBrush}"
             CornerRadius="4"
             AutomationProperties.Name="密码" />
```

- [ ] **Step 2: 删除重复行为与旧样式**

1. 删除 `Main/Behaviors/PasswordBoxAssistant.cs`。
2. 从 `Main/Resources/IndustrialTheme.xaml` 删除 `IndustrialPasswordBoxStyle` 及其全部模板触发器。
3. 确认 `LoginView.xaml` 中不再存在 `PasswordBox`、`PasswordBoxAssistant` 或 `IndustrialPasswordBoxStyle`。

- [ ] **Step 3: 更新设计契约**

在 `DESIGN.md` 的运行时映射中加入：

```markdown
- 特殊控件统一来源：`WpfControlLibrary`
- 密码输入控件：`WpfControlLibrary.Controls.Passwork`
```

在 `UX-CONTRACT.md` 增加：

```markdown
## 特殊控件所有权
- 密码输入：`UI:Passwork`
- 密码显示/隐藏由控件内部维护
- 登录页不得直接使用原生 `PasswordBox`
```

- [ ] **Step 4: 运行现有登录测试**

Run:

```powershell
dotnet test Main.Tests/Main.Tests.csproj --no-restore
```

Expected: 现有 4 个测试全部通过，登录 ViewModel 行为没有回归。

- [ ] **Step 5: 运行完整解决方案测试和构建**

Run:

```powershell
dotnet test AutomationControlSystem.slnx --no-restore
dotnet build AutomationControlSystem.slnx --no-restore
```

Expected: 所有测试通过；构建成功，`0` 个警告、`0` 个错误。

- [ ] **Step 6: 手工验证登录页**

Run:

```powershell
dotnet run --project Main/Main.csproj
```

Expected:

- 登录页显示 `UI:Passwork` 控件。
- 点击“显示”后密码变为明文，点击“隐藏”后恢复掩码。
- 输入 `admin / 123456` 后仍能进入 `MainWindow`。
- 输入错误账号时显示内联错误，不弹出系统对话框。
- 普通 Tab/Enter 键盘操作可用。

- [ ] **Step 7: 提交**

```bash
git add Main DESIGN.md UX-CONTRACT.md
git commit -m "refactor: use Passwork in login view"
```

### Task 4: 最终审计与推送

**Files:**
- Modify: 无新增业务文件
- Verify: `AutomationControlSystem.slnx`、`Main`、`WpfControlLibrary`、`WpfControlLibrary.Tests`

**Interfaces:**
- Consumes: Task 1 至 Task 3 的全部实现
- Produces: 可推送的完整提交链和验证记录

- [ ] **Step 1: 检查仓库状态**

Run:

```powershell
git status --short --branch
```

Expected: 工作区干净，当前分支跟踪 `origin/main`。

- [ ] **Step 2: 搜索旧的密码实现**

Run:

```powershell
Get-ChildItem Main -Recurse -File -Include *.cs,*.xaml | Select-String -Pattern 'PasswordBoxAssistant|IndustrialPasswordBoxStyle|behaviors:PasswordBox'
```

Expected: 无匹配结果。

- [ ] **Step 3: 运行静态设计审计**

Run:

```powershell
& 'C:\\Users\\Administrator\\.cache\\codex-runtimes\\codex-primary-runtime\\dependencies\\python\\python.exe' 'C:\\Users\\Administrator\\.codex\\plugins\\cache\\openai-curated-remote\\frontend-design-premium\\1.4.0\\skills\\frontend-design-premium\\scripts\\audit_project.py' 'H:\\程序集\\设备控制系统\\AutomationControlSystem' --mode strict
```

Expected: 无阻断项。

- [ ] **Step 4: 推送全部提交**

Run:

```powershell
git push origin main
```

Expected: `main` 成功更新到远程仓库。

