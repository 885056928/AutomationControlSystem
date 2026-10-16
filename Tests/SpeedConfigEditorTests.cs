using System.IO;
using BasicConfig.Services;
using Tool.ViewModels;

namespace Tests;

public sealed class SpeedConfigEditorTests
{
    [Fact]
    public void Editor_SwitchesAxesSavesAllGroupsAndCancelDoesNotCreateFiles()
    {
        WithDirectory(directory =>
        {
            var vm = new SpeedConfigViewModel(directory);
            vm.LoadCommand.Execute(null);
            Assert.Equal(2, vm.Axes.Count);
            Assert.Equal("X", vm.SelectedAxis!.AxisName);
            var path = vm.LoadedPath;
            Assert.False(File.Exists(path));
            vm.EditCommand.Execute(null);
            vm.Fields.Single(f => f.Key == "Relative.Velocity").Value = "12";
            vm.SelectedAxis = vm.Axes[1];
            Assert.Equal("X", vm.SelectedAxis.AxisName);
            vm.CancelCommand.Execute(null);
            Assert.False(File.Exists(path));
            vm.SelectedAxis = vm.Axes[1];
            Assert.Equal("Y", vm.SelectedAxis!.AxisName);
            vm.EditCommand.Execute(null);
            vm.Fields.Single(f => f.Key == "Home.Mode").Value = "35";
            vm.Fields.Single(f => f.Key == "Home.Offset").Value = "-2";
            vm.Fields.Single(f => f.Key == "Home.ClearPositionAfterHome").Value = "否";
            vm.Fields.Single(f => f.Key == "Absolute.Velocity").Value = "20";
            vm.Fields.Single(f => f.Key == "Relative.Velocity").Value = "10";
            vm.Fields.Single(f => f.Key == "Velocity.StartVelocity").Value = "0";
            vm.Fields.Single(f => f.Key == "JogVelocity").Value = "3";
            vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing);
            var saved = new AxisSpeedConfigService(directory).Load(vm.SelectedAxis);
            Assert.Equal(20m, saved.Absolute.Velocity); Assert.Equal(10m, saved.Relative.Velocity);
            Assert.Equal(35, saved.Home.Mode); Assert.Equal(-2m, saved.Home.Offset);
            Assert.False(saved.Home.ClearPositionAfterHome); Assert.Equal(0m, saved.Velocity.StartVelocity);
            Assert.Equal(3m, saved.JogVelocity); Assert.False(File.Exists(path));
        });
    }

    [Fact]
    public void Editor_InvalidTextAndExternalFileOrAxisChangesKeepDraft()
    {
        WithDirectory(directory =>
        {
            var vm = new SpeedConfigViewModel(directory); vm.LoadCommand.Execute(null);
            vm.EditCommand.Execute(null);
            var field = vm.Fields.Single(f => f.Key == "Absolute.Acceleration");
            foreach (var input in new[] { "abc", "0", "-1" })
            {
                field.Value = input; vm.SaveCommand.Execute(null);
                Assert.True(vm.IsEditing); Assert.False(File.Exists(vm.LoadedPath));
            }
            field.Value = "10";
            Directory.CreateDirectory(Path.GetDirectoryName(vm.LoadedPath)!);
            File.WriteAllText(vm.LoadedPath, "[]");
            vm.SaveCommand.Execute(null);
            Assert.True(vm.IsEditing); Assert.Equal("[]", File.ReadAllText(vm.LoadedPath));
            Assert.Contains("修改", vm.StatusMessage);
            vm.CancelCommand.Execute(null);
            Assert.False(vm.IsEditing); Assert.False(vm.EditCommand.CanExecute(null));
            File.Delete(vm.LoadedPath); vm.LoadCommand.Execute(null); vm.EditCommand.Execute(null);
            vm.Fields.Single(f => f.Key == "JogVelocity").Value = "5";
            File.AppendAllText(Path.Combine(directory, "AxisConfig.json"), " ");
            vm.SaveCommand.Execute(null);
            Assert.True(vm.IsEditing); Assert.False(File.Exists(vm.LoadedPath));
        });
    }

    [Fact]
    public void LegacyFile_ReadCancelAndSavePreserveOriginalUntilExplicitSave()
    {
        WithDirectory(directory =>
        {
            var service = new AxisSpeedConfigService(directory);
            Directory.CreateDirectory(service.DirectoryPath);
            var legacy = Path.Combine(service.DirectoryPath, "Axis0Speed.json");
            var original = "{\"AxisNo\":0,\"AxisName\":\"X\",\"AbsoluteVelocity\":7}";
            File.WriteAllText(legacy, original);
            var vm = new SpeedConfigViewModel(directory); vm.LoadCommand.Execute(null);
            Assert.Equal("7", vm.Fields.Single(f => f.Key == "Absolute.Velocity").Value);
            Assert.False(File.Exists(vm.LoadedPath));
            vm.EditCommand.Execute(null);
            vm.Fields.Single(f => f.Key == "Home.Mode").Value = "1.5";
            vm.SaveCommand.Execute(null); Assert.True(vm.IsEditing);
            vm.CancelCommand.Execute(null);
            Assert.Equal(original, File.ReadAllText(legacy)); Assert.False(File.Exists(vm.LoadedPath));
            vm.EditCommand.Execute(null); vm.Fields.Single(f => f.Key == "Absolute.Velocity").Value = "9";
            vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing); Assert.True(File.Exists(vm.LoadedPath));
            Assert.Equal(original, File.ReadAllText(legacy));
            Assert.Equal(9m, service.Load(vm.SelectedAxis!).Absolute.Velocity);
        });
    }

    [Fact]
    public void FileValues_PopulateEveryGroupAndReentryRefreshesSelectedAxisWithoutReplacingDraft()
    {
        WithDirectory(directory =>
        {
            var service = new AxisSpeedConfigService(directory);
            var saved = new BasicConfig.Models.AxisSpeedConfiguration
            {
                AxisNo = 7, AxisName = "Y",
                Home = new() { Mode = 35, SearchVelocity = 5, CrawlVelocity = 1, Acceleration = 50, Jerk = 0, Offset = -2, ClearPositionAfterHome = false },
                Relative = new() { Velocity = 10, StartVelocity = 0, StopVelocity = 0, Acceleration = 100, Deceleration = 90, AccelerationJerk = 200, DecelerationJerk = 180 },
                Absolute = new() { Velocity = 20, StartVelocity = 1, StopVelocity = 0, Acceleration = 200, Deceleration = 190, AccelerationJerk = 400, DecelerationJerk = 380 },
                Velocity = new() { Velocity = 30, StartVelocity = 2, StopVelocity = 1, Acceleration = 300, Deceleration = 290, AccelerationJerk = 600, DecelerationJerk = 580 },
                JogVelocity = 3
            };
            service.Save(saved);
            var original = File.ReadAllText(service.GetConfigPath("Y"));
            var vm = new SpeedConfigViewModel(directory); vm.LoadExisting(); vm.SelectedAxis = vm.Axes[1];
            var expected = new[] { "35", "5", "1", "50", "0", "-2", "否", "10", "0", "0", "100", "90", "200", "180", "20", "1", "0", "200", "190", "400", "380", "30", "2", "1", "300", "290", "600", "580", "3" };
            Assert.Equal(expected, vm.Fields.Select(parameter => parameter.Value));
            Assert.Equal(original, File.ReadAllText(service.GetConfigPath("Y")));
            saved.Relative.Velocity = 42; service.Save(saved);
            vm.LoadExisting();
            Assert.Equal("Y", vm.SelectedAxis!.AxisName);
            Assert.Equal("42", vm.Fields.Single(parameter => parameter.Key == "Relative.Velocity").Value);
            vm.EditCommand.Execute(null);
            vm.Fields.Single(parameter => parameter.Key == "Relative.Velocity").Value = "99";
            saved.Relative.Velocity = 43; service.Save(saved);
            vm.LoadExisting();
            Assert.True(vm.IsEditing);
            Assert.Equal("99", vm.Fields.Single(parameter => parameter.Key == "Relative.Velocity").Value);
            vm.CancelCommand.Execute(null);
            Assert.Equal("43", vm.Fields.Single(parameter => parameter.Key == "Relative.Velocity").Value);
        });
    }

    [Fact]
    public async Task Page_RendersFieldsAndMenuRoutesByName()
    {
        await StaTestRunner.RunAsync(() => WithDirectory(directory =>
        {
            var vm = new SpeedConfigViewModel(directory); vm.LoadCommand.Execute(null);
            var view = new Tool.Views.SpeedConfigView { DataContext = vm };
            var window = new System.Windows.Window { Content = view, Width = 1024, Height = 680, Opacity = 0, ShowInTaskbar = false };
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Tool;component/Resources/ToolTheme.xaml", UriKind.Relative) });
            Exception? error = null;
            window.Loaded += (_, _) =>
            {
                try
                {
                    var selector = (System.Windows.Controls.ComboBox)view.FindName("AxisSelector");
                    Assert.Equal(2, selector.Items.Count);
                    Assert.NotNull(selector.ItemTemplate);
                    Assert.Contains(VisualChildren(selector).OfType<System.Windows.Controls.TextBlock>(), block => block.Text == "X");
                    selector.IsDropDownOpen = true; window.UpdateLayout(); Assert.True(selector.IsDropDownOpen);
                    selector.IsDropDownOpen = false;
                    vm.EditCommand.Execute(null); window.UpdateLayout(); Assert.False(selector.IsEnabled);
                    vm.SelectedGroup = "相对运动"; window.UpdateLayout();
                    var fields = (System.Windows.Controls.ItemsControl)view.FindName("ParameterFields");
                    Assert.Equal(7, fields.Items.Count);
                    Assert.Equal("运行速度", ((SpeedParameterViewModel)fields.Items[0]).Title);
                    var editor = VisualChildren(view).OfType<System.Windows.Controls.TextBox>().Single(box => System.Windows.Automation.AutomationProperties.GetName(box) == "运行速度");
                    Assert.Equal(32, editor.Height);
                    Assert.Equal("#FF293036", ((System.Windows.Media.SolidColorBrush)editor.Background).Color.ToString());
                    editor.Text = "invalid-number";
                    editor.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                    vm.SaveCommand.Execute(null); Assert.True(vm.IsEditing); Assert.False(File.Exists(vm.LoadedPath));
                    editor.Text = "12.5"; editor.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                    window.UpdateLayout();
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using (var image = File.Create(Path.Combine(Path.GetTempPath(), "SpeedConfigPreview.png"))) encoder.Save(image);
                    vm.CancelCommand.Execute(null); window.UpdateLayout(); Assert.True(selector.IsEnabled);
                    selector.SelectedItem = vm.Axes[1];
                    selector.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedItemProperty)!.UpdateSource();
                    Assert.Equal("Y", vm.SelectedAxis!.AxisName);
                    vm.SelectedGroup = "回原"; vm.EditCommand.Execute(null); window.UpdateLayout();
                    var boolean = VisualChildren(view).OfType<System.Windows.Controls.ComboBox>().Single(box => System.Windows.Automation.AutomationProperties.GetName(box) == "回原后是否清除坐标");
                    Assert.True(boolean.IsVisible); Assert.Equal(3, boolean.Items.Count);
                    boolean.SelectedItem = "是";
                    boolean.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedItemProperty)!.UpdateSource();
                    Assert.Equal("是", vm.Fields.Single(f => f.IsBoolean).Value);
                    vm.CancelCommand.Execute(null);
                }
                catch (Exception exception) { error = exception; }
                finally { window.Close(); }
            };
            window.ShowDialog();
            if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            using var main = new ToolMainViewModel(new Common.Services.AppMenuConfigService(Path.Combine(directory, "Menus.json")));
            main.SelectedMenu = main.MenuItems.Single(item => item.Name == "SpeedConfig");
            Assert.Equal("SpeedConfig", main.SelectedPageName);
            Assert.Equal(main.SpeedConfig.StatusMessage, main.StatusMessage);
        }));
    }

    private static IEnumerable<System.Windows.DependencyObject> VisualChildren(System.Windows.DependencyObject parent)
    {
        yield return parent;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in VisualChildren(System.Windows.Media.VisualTreeHelper.GetChild(parent, i))) yield return child;
    }

    private static void WithDirectory(Action<string> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), "speed-editor-" + Guid.NewGuid().ToString("N"));
        try
        {
            new AxisConfigService(directory).Save([new() { AxisNo = 0, AxisName = "X", Type = "EtelAxis" }, new() { AxisNo = 7, AxisName = "Y", Type = "EtelAxis" }]);
            action(directory);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
