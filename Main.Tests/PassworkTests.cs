using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using WpfControlLibrary.Controls;

namespace Main.Tests;

public sealed class PassworkTests
{
    [Fact]
    public async Task Constructor_UsesExpectedDefaults()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var control = CreateControl();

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
            var control = CreateControl();
            control.Password = passwordValue;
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
            var control = CreateControl();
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
            var control = CreateControl();
            var changes = 0;
            control.PasswordChanged += (_, _) => changes++;

            control.Password = " ";
            control.Password = " ";
            control.Password = "密码";

            Assert.Equal(2, changes);
        });
    }


    [Fact]
    public async Task Toggle_UsesEyeIconsInsteadOfText()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var control = CreateControl();
            Assert.True(control.ApplyTemplate());

            var toggle = (ToggleButton)control.Template.FindName("PART_VisibilityToggle", control)!;
            Assert.True(toggle.ApplyTemplate());
            var showIcon = toggle.Template.FindName("ShowPasswordIcon", toggle) as Path;
            var hideIcon = toggle.Template.FindName("HidePasswordIcon", toggle) as Path;

            control.UpdateLayout();

            Assert.Null(toggle.Content);
            Assert.NotNull(showIcon);
            Assert.NotNull(hideIcon);
            Assert.Equal(Visibility.Visible, showIcon!.Visibility);
            Assert.Equal(Visibility.Collapsed, hideIcon!.Visibility);

            toggle.IsChecked = true;
            control.UpdateLayout();

            Assert.Equal(Visibility.Collapsed, showIcon.Visibility);
            Assert.Equal(Visibility.Visible, hideIcon.Visibility);
        });
    }    private static Passwork CreateControl()
    {
        return new Passwork { Style = LoadDefaultStyle() };
    }

    private static Style LoadDefaultStyle()
    {
        var resources = (ResourceDictionary)Application.LoadComponent(
            new Uri("/WpfControlLibrary;component/Themes/Generic.xaml", UriKind.Relative));

        return (Style)resources[typeof(Passwork)];
    }
}
