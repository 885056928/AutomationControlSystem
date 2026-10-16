using Common.Models;

namespace Tests;

public sealed class IoConfigEditorTests
{
    [Fact]
    public void Editor_LoadsLegacyUnnamedOutputAndAllowsExplicitNameRepairWithoutAutomaticWrites()
    {
        using var files = new AxisControlConfigFixture();
        var io = new BasicConfig.Services.IoConfigService(files.Directory);
        io.SaveOutputs([new() { Id = "Q0002.16", Name = "", Description = "编带清洁载带抽尘电磁阀", ControllerId = "YK_Ethercat" }]);
        var before = System.IO.File.ReadAllBytes(io.OutputConfigPath);
        var vm = new Tool.ViewModels.IoConfigViewModel(files.Directory) { SelectedDirection = "输出IO" };
        vm.LoadCommand.Execute(null);
        Assert.Equal("Q0002.16", Assert.Single(vm.Points).Id);
        Assert.Equal(before, System.IO.File.ReadAllBytes(io.OutputConfigPath));
        vm.SelectedPoint = vm.Points[0]; vm.EditCommand.Execute(null);
        Assert.NotNull(vm.Draft); vm.CancelCommand.Execute(null);
        Assert.Equal(before, System.IO.File.ReadAllBytes(io.OutputConfigPath));
        vm.EditCommand.Execute(null); vm.Draft!.Name = "DO_CleanVacuum"; vm.SaveCommand.Execute(null);
        Assert.False(vm.IsEditing);
        Assert.Equal("DO_CleanVacuum", Assert.Single(io.LoadOutputs()).Name);
    }

    [Fact]
    public void ToolDefaults_IncludeIoConfigurationRoute()
    {
        Assert.Contains(AppMenuDefaults.CreateTool().Menus, menu => menu.Name == "IoConfig" && menu.Title == "IO配置");
    }
    [Theory]
    [InlineData("输入IO")]
    [InlineData("输出IO")]
    public void Editor_AddEditCancelAndDelete_PersistOnlyTheLoadedFile(string direction)
    {
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "io-editor-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new BasicConfig.Services.IoConfigService(directory);
            service.LoadInputs(); service.LoadOutputs();
            var vm = new Tool.ViewModels.IoConfigViewModel(directory) { SelectedDirection = direction };
            vm.LoadCommand.Execute(null);
            var path = vm.LoadedPath;
            var other = direction == "输入IO" ? service.OutputConfigPath : service.InputConfigPath;
            var untouched = System.IO.File.ReadAllText(other);
            var original = System.IO.File.ReadAllText(path);
            vm.EditCommand.Execute(null);
            vm.Draft!.Description = "未保存";
            Assert.False(vm.CanNavigate);
            vm.SelectedDirection = direction == "输入IO" ? "输出IO" : "输入IO";
            Assert.Equal(direction, vm.SelectedDirection);
            Assert.Equal(original, System.IO.File.ReadAllText(path));
            vm.CancelCommand.Execute(null);
            Assert.Equal(original, System.IO.File.ReadAllText(path));
            vm.AddCommand.Execute(null);
            vm.Draft!.Id = "X0001.00"; vm.Draft.Name = "TEST_IO"; vm.Draft.Description = "测试点";
            vm.Draft.Group = "Test"; vm.Draft.Tube = "2-IO0"; vm.Draft.Reverse = true; vm.Draft.IsEnabled = false;
            vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing);
            Assert.Equal(2, vm.Points.Count);
            vm.SelectedPoint = vm.Points.Single(p => p.Id == "X0001.00");
            Assert.True(vm.SelectedPoint.Reverse); Assert.False(vm.SelectedPoint.IsEnabled);
            vm.EditCommand.Execute(null); vm.Draft!.Description = "修改后"; vm.SaveCommand.Execute(null);
            vm.SelectedPoint = vm.Points.Single(p => p.Id == "X0001.00");
            Assert.Equal("修改后", vm.SelectedPoint.Description);
            var beforeDelete = System.IO.File.ReadAllText(path);
            vm.DeleteCommand.Execute(null);
            Assert.True(vm.IsDeletePending); Assert.Equal(beforeDelete, System.IO.File.ReadAllText(path));
            vm.CancelDeleteCommand.Execute(null); Assert.Equal(beforeDelete, System.IO.File.ReadAllText(path));
            vm.DeleteCommand.Execute(null); vm.ConfirmDeleteCommand.Execute(null);
            Assert.Single(vm.Points); Assert.False(vm.IsDeletePending);
            Assert.Equal(untouched, System.IO.File.ReadAllText(other));
        }
        finally { if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, true); }
    }

    [Fact]
    public void Editor_InvalidOrStaleSave_PreservesFileAndDraft()
    {
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "io-editor-stale-" + Guid.NewGuid().ToString("N"));
        try
        {
            var vm = new Tool.ViewModels.IoConfigViewModel(directory);
            vm.LoadCommand.Execute(null);
            var original = System.IO.File.ReadAllText(vm.LoadedPath);
            vm.AddCommand.Execute(null);
            vm.SaveCommand.Execute(null);
            Assert.True(vm.IsEditing); Assert.Equal(original, System.IO.File.ReadAllText(vm.LoadedPath));
            vm.Draft!.Id = vm.Points[0].Id; vm.Draft.Name = "Another";
            vm.SaveCommand.Execute(null);
            Assert.True(vm.IsEditing); Assert.Equal(original, System.IO.File.ReadAllText(vm.LoadedPath));
            vm.Draft.Id = "NEW";
            System.IO.File.WriteAllText(vm.LoadedPath, "[]");
            vm.SaveCommand.Execute(null);
            Assert.True(vm.IsEditing); Assert.Equal("[]", System.IO.File.ReadAllText(vm.LoadedPath));
            Assert.Equal("NEW", vm.Draft.Id);
            Assert.Contains("其他程序", vm.StatusMessage);
            vm.CancelCommand.Execute(null); vm.LoadCommand.Execute(null);
            Assert.Empty(vm.Points);
        }
        finally { if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, true); }
    }
    [Fact]
    public async Task IoPage_RendersAndMenusRouteByName()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "io-page-" + Guid.NewGuid().ToString("N"));
            try
            {
                var vm = new Tool.ViewModels.IoConfigViewModel(directory);
                vm.LoadCommand.Execute(null);
                var view = new Tool.Views.IoConfigView { DataContext = vm };
                var window = new System.Windows.Window { Content = view, Width = 1120, Height = 720, Opacity = 0, ShowInTaskbar = false };
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Tool;component/Resources/ToolTheme.xaml", UriKind.Relative) });
                var loaded = false;
                Exception? renderingError = null;
                window.Loaded += (_, _) =>
                {
                    try
                    {
                        loaded = true;
                        var grid = FindVisual<System.Windows.Controls.DataGrid>(view);
                        var pathBox = VisualChildren(view).OfType<System.Windows.Controls.TextBox>().Single(box => System.Windows.Automation.AutomationProperties.GetName(box) == "IO配置文件");
                        Assert.Equal(vm.ConfigFilePath, pathBox.Text);
                        Assert.Equal("ConfigFilePath", pathBox.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.ParentBinding.Path.Path);
                        Assert.Contains(VisualChildren(view).OfType<System.Windows.Controls.Button>(), button => Equals(button.Content, "选择文件"));
                        var row = (System.Windows.Controls.DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);
                        var cell = FindVisual<System.Windows.Controls.DataGridCell>(row);
                        var text = (System.Windows.Controls.TextBlock)grid.Columns[0].GetCellContent(row);
                        Assert.Equal(vm.Points[0].Id, text.Text);
                        // 选中行在失去焦点和编辑锁定后仍应保持深色背景，避免浅色文字被系统浅色选中背景淹没。
                        foreach (var selected in new[] { false, true })
                        {
                            grid.SelectedIndex = selected ? 0 : -1;
                            foreach (var enabled in new[] { true, false })
                            {
                                grid.IsEnabled = enabled;
                                grid.UpdateLayout();
                                var background = cell.Background as System.Windows.Media.SolidColorBrush;
                                if (background is not null && background.Color.A > 0)
                                    Assert.True(background.Color.R < 128 && background.Color.G < 128 && background.Color.B < 128,
                                        $"选中={selected}, 启用={enabled}, 单元格背景={background.Color}, 文字={text.Foreground}");
                            }
                        }
                        grid.ClearValue(System.Windows.UIElement.IsEnabledProperty);
                        var search = (System.Windows.Controls.TextBox)view.FindName("IoSearchBox");
                        Assert.True(search.ActualWidth > 120);
                        search.Text = "无匹配测试";
                        search.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                        Assert.Equal("无匹配测试", vm.SearchText);
                        Assert.Empty(grid.Items.Cast<object>());
                        vm.ClearSearchCommand.Execute(null);
                        grid.UpdateLayout();
                        Assert.Equal(string.Empty, search.Text);
                        Assert.Single(grid.Items.Cast<object>());
                        Assert.Equal(8, grid.Columns.Count);
                        vm.EditCommand.Execute(null); view.UpdateLayout();
                        var controller = (System.Windows.Controls.TextBox)view.FindName("ControllerIdEditor");
                        controller.Text = "UI_Controller";
                        controller.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                        Assert.Equal("UI_Controller", vm.Draft!.ControllerId);
                        vm.SaveCommand.Execute(null);
                        Assert.Equal("UI_Controller", Assert.Single(vm.Points).ControllerId);
                    }
                    catch (Exception exception) { renderingError = exception; }
                    finally { window.Close(); }
                };
                window.ShowDialog();
                Assert.True(loaded);
                if (renderingError is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(renderingError).Throw();
                var menuService = new Common.Services.AppMenuConfigService(System.IO.Path.Combine(directory, "AppMenuConfig.json"));
                using var main = new Tool.ViewModels.ToolMainViewModel(menuService);
                main.SelectedMenu = main.MenuItems.Single(menu => menu.Name == "IoConfig");
                Assert.Equal("IoConfig", main.SelectedPageName);
                Assert.Same(main.IoConfig.StatusMessage, main.StatusMessage);
            }
            finally { if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, true); }
        });
    }
    [Fact]
    public async Task Search_FiltersMetadataAndKeepsUnmatchedPointsWhenSaving()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "io-search-" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = new BasicConfig.Services.IoConfigService(directory);
                service.SaveInputs([
                    new() { Id = "I0000.00", Name = "DI_Start", Description = "启动按钮", Group = "Main", Tube = "1-DI0" },
                    new() { Id = "I0000.01", Name = "DI_Stop", Description = "停止按钮", Group = "Other", Tube = "1-DI1" }
                ]);
                service.SaveOutputs([new() { Id = "Q0000.00", Name = "DO_Start", Description = "启动灯", Group = "Main", Tube = "1-DO0" }]);
                var vm = new Tool.ViewModels.IoConfigViewModel(directory);
                vm.LoadCommand.Execute(null);
                var original = System.IO.File.ReadAllText(vm.LoadedPath);
                foreach (var query in new[] { "i0000.00", "di_start", "启动", "main", "1-di0", "  DI_START  " })
                {
                    vm.SearchText = query;
                    Assert.Equal("I0000.00", Assert.Single(vm.PointsView.Cast<BasicConfig.Models.IoPointConfiguration>()).Id);
                    Assert.Equal("I0000.00", vm.SelectedPoint!.Id);
                }
                Assert.Equal(original, System.IO.File.ReadAllText(vm.LoadedPath));
                vm.SearchText = "不存在";
                Assert.Empty(vm.PointsView.Cast<object>());
                Assert.Null(vm.SelectedPoint);
                Assert.False(vm.EditCommand.CanExecute(null));
                Assert.Contains("无匹配点位", vm.SearchSummary);
                vm.ClearSearchCommand.Execute(null);
                Assert.Equal(2, vm.PointsView.Cast<object>().Count());
                vm.SearchText = "   ";
                Assert.Equal(2, vm.PointsView.Cast<object>().Count());
                vm.SearchText = "启动";
                vm.EditCommand.Execute(null);
                vm.SearchText = "停止";
                vm.ClearSearchCommand.Execute(null);
                Assert.Equal("启动", vm.SearchText);
                vm.Draft!.Description = "启动按钮修改";
                vm.SaveCommand.Execute(null);
                Assert.Equal(2, service.LoadInputs().Count);
                Assert.Equal("停止按钮", service.LoadInputs()[1].Description);
                Assert.Single(vm.PointsView.Cast<object>());
                vm.DeleteCommand.Execute(null);
                vm.SearchText = "停止";
                Assert.Equal("启动", vm.SearchText);
                vm.CancelDeleteCommand.Execute(null);
                vm.SelectedDirection = "输出IO";
                Assert.Equal("Q0000.00", Assert.Single(vm.PointsView.Cast<BasicConfig.Models.IoPointConfiguration>()).Id);
                Assert.Equal("启动", vm.SearchText);
            }
            finally { if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory, true); }
        });
    }

    private static T FindVisual<T>(System.Windows.DependencyObject parent) where T : System.Windows.DependencyObject
    {
        return VisualChildren(parent).OfType<T>().First();
    }

    private static IEnumerable<System.Windows.DependencyObject> VisualChildren(System.Windows.DependencyObject parent)
    {
        yield return parent;
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
            foreach (var child in VisualChildren(System.Windows.Media.VisualTreeHelper.GetChild(parent, index)))
                yield return child;
    }
}
