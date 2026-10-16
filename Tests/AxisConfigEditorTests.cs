using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Tool.ViewModels;

namespace Tests;

public sealed class AxisConfigEditorTests
{
    [Fact]
    public void Editor_CrudCancelAndSearchPreserveUnmatchedAxes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-editor-" + Guid.NewGuid().ToString("N"));
        try
        {
            var vm = new AxisConfigViewModel(directory);
            Assert.False(File.Exists(Path.Combine(directory, "AxisConfig.json")));
            vm.LoadCommand.Execute(null);
            var original = File.ReadAllText(vm.LoadedPath);
            vm.EditCommand.Execute(null);
            vm.Draft!.Description = "未保存";
            vm.SearchText = "test";
            Assert.Equal(string.Empty, vm.SearchText);
            vm.CancelCommand.Execute(null);
            Assert.Equal(original, File.ReadAllText(vm.LoadedPath));
            vm.AddCommand.Execute(null);
            vm.AxisNumberText = "7";
            vm.Draft!.AxisName = "Y"; vm.Draft.Description = "Y移动轴"; vm.Draft.Group = "Auxiliary"; vm.Draft.Type = "OtherAxis";
            vm.SaveCommand.Execute(null);
            Assert.False(vm.IsEditing);
            Assert.Equal(2, vm.Axes.Count);
            foreach (var query in new[] { "7", "y", "Y移动", "auxiliary", "otheraxis", "  OtherAxis  " })
            {
                vm.SearchText = query;
                Assert.Equal(7, Assert.Single(vm.AxesView.Cast<AxisConfiguration>()).AxisNo);
            }
            vm.EditCommand.Execute(null); vm.Draft!.Description = "修改后的Y"; vm.SaveCommand.Execute(null);
            var service = new AxisConfigService(directory);
            Assert.Equal(2, service.Load().Count);
            Assert.Equal("X", service.Load()[0].AxisName);
            Assert.Equal("修改后的Y", service.Load()[1].Description);
            vm.SearchText = "missing";
            Assert.Null(vm.SelectedAxis); Assert.False(vm.EditCommand.CanExecute(null));
            vm.ClearSearchCommand.Execute(null);
            vm.SelectedAxis = vm.Axes.Single(axis => axis.AxisNo == 7);
            var beforeDelete = File.ReadAllText(vm.LoadedPath);
            vm.DeleteCommand.Execute(null);
            Assert.True(vm.IsDeletePending);
            Assert.Equal(beforeDelete, File.ReadAllText(vm.LoadedPath));
            vm.CancelDeleteCommand.Execute(null);
            Assert.Equal(beforeDelete, File.ReadAllText(vm.LoadedPath));
            vm.DeleteCommand.Execute(null); vm.ConfirmDeleteCommand.Execute(null);
            Assert.Single(service.Load());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void Editor_InvalidNumbersDuplicatesAndStaleFilesKeepDraft()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-editor-invalid-" + Guid.NewGuid().ToString("N"));
        try
        {
            var vm = new AxisConfigViewModel(directory);
            vm.LoadCommand.Execute(null);
            var original = File.ReadAllText(vm.LoadedPath);
            vm.AddCommand.Execute(null);
            vm.Draft!.AxisName = "Y"; vm.Draft.Type = "EtelAxis";
            foreach (var number in new[] { "", "abc", "-1", "1.5", "2147483648", "0" })
            {
                vm.AxisNumberText = number;
                vm.SaveCommand.Execute(null);
                Assert.True(vm.IsEditing);
                Assert.Equal(original, File.ReadAllText(vm.LoadedPath));
            }
            vm.AxisNumberText = "1"; vm.Draft.AxisName = "x";
            vm.SaveCommand.Execute(null); Assert.True(vm.IsEditing);
            vm.Draft.AxisName = "Y"; vm.Draft.Type = " ";
            vm.SaveCommand.Execute(null); Assert.True(vm.IsEditing);
            vm.Draft.Type = "EtelAxis";
            File.WriteAllText(vm.LoadedPath, "[]");
            vm.SaveCommand.Execute(null);
            Assert.True(vm.IsEditing); Assert.Equal("[]", File.ReadAllText(vm.LoadedPath));
            Assert.Contains("其他程序", vm.StatusMessage);
            vm.CancelCommand.Execute(null); vm.LoadCommand.Execute(null);
            Assert.Empty(vm.Axes);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Page_RendersSixColumnsAndMenuRoutesByName()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "axis-editor-ui-" + Guid.NewGuid().ToString("N"));
            try
            {
                var vm = new AxisConfigViewModel(directory);
                vm.LoadCommand.Execute(null);
                var view = new Tool.Views.AxisConfigView { DataContext = vm };
                var window = new System.Windows.Window { Content = view, Width = 1120, Height = 720, Opacity = 0, ShowInTaskbar = false };
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Tool;component/Resources/ToolTheme.xaml", UriKind.Relative) });
                Exception? error = null;
                window.Loaded += (_, _) =>
                {
                    try
                    {
                        var grid = VisualChildren(view).OfType<System.Windows.Controls.DataGrid>().Single();
                        var pathBox = VisualChildren(view).OfType<System.Windows.Controls.TextBox>().Single(box => System.Windows.Automation.AutomationProperties.GetName(box) == "轴配置文件");
                        Assert.Equal(vm.ConfigFilePath, pathBox.Text);
                        Assert.Equal("ConfigFilePath", pathBox.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.ParentBinding.Path.Path);
                        Assert.Contains(VisualChildren(view).OfType<System.Windows.Controls.Button>(), button => Equals(button.Content, "选择文件"));
                        Assert.Equal(6, grid.Columns.Count); Assert.Single(grid.Items.Cast<object>());
                        var row = (System.Windows.Controls.DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);
                        Assert.Equal("X", ((System.Windows.Controls.TextBlock)grid.Columns[1].GetCellContent(row)).Text);
                        var search = (System.Windows.Controls.TextBox)view.FindName("AxisSearchBox");
                        search.Text = "不存在";
                        search.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                        Assert.Empty(grid.Items.Cast<object>());
                        vm.ClearSearchCommand.Execute(null); grid.UpdateLayout();
                        Assert.Single(grid.Items.Cast<object>());
                        vm.EditCommand.Execute(null); view.UpdateLayout();
                        var number = VisualChildren(view).OfType<System.Windows.Controls.TextBox>().Single(box => System.Windows.Automation.AutomationProperties.GetName(box) == "轴编号");
                        number.Text = "not-a-number";
                        number.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                        Assert.Equal("not-a-number", vm.AxisNumberText);
                        vm.SaveCommand.Execute(null);
                        Assert.True(vm.IsEditing);
                        Assert.Equal(0, Assert.Single(new AxisConfigService(directory).Load()).AxisNo);
                        vm.CancelCommand.Execute(null);
                        vm.EditCommand.Execute(null); view.UpdateLayout();
                        var controller = (System.Windows.Controls.TextBox)view.FindName("ControllerIdEditor");
                        controller.Text = "UI_Controller";
                        controller.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                        Assert.Equal("UI_Controller", vm.Draft!.ControllerId);
                        vm.SaveCommand.Execute(null);
                        Assert.Equal("UI_Controller", Assert.Single(new AxisConfigService(directory).Load()).ControllerId);
                    }
                    catch (Exception exception) { error = exception; }
                    finally { window.Close(); }
                };
                window.ShowDialog();
                if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
                var menus = new Common.Services.AppMenuConfigService(Path.Combine(directory, "AppMenuConfig.json"));
                using var main = new ToolMainViewModel(menus);
                main.SelectedMenu = main.MenuItems.Single(menu => menu.Name == "AxisConfig");
                Assert.Equal("AxisConfig", main.SelectedPageName);
                Assert.Equal(main.AxisConfig.StatusMessage, main.StatusMessage);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        });
    }

    private static IEnumerable<System.Windows.DependencyObject> VisualChildren(System.Windows.DependencyObject parent)
    {
        yield return parent;
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
            foreach (var child in VisualChildren(System.Windows.Media.VisualTreeHelper.GetChild(parent, index))) yield return child;
    }
}
