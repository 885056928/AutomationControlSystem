using System.IO;
using BasicConfig.Services;
using Motion.Services;
using Pages.ViewModels;
using RunTimeData.Services;

namespace Tests;

public sealed class AxisControlConfigurationTests
{
    [Fact]
    public async Task Parameters_LoadAllFieldsAndRefreshWithoutChangingRuntimeAxes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-parameters-" + Guid.NewGuid().ToString("N"));
        var service = new AxisConfigService(directory);
        service.Save([
            new() { AxisNo = 34, AxisName = "Pusher", Description = "推料轴", Group = "Aux", Type = "AxisYK_Ethercat" },
            new() { AxisNo = 0, AxisName = "Elevator", Description = "升降轴", Group = "Main", Type = "OtherAxis" }
        ]);
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new AxisControlViewModel(session, service);
            Assert.False(session.IsConnected);
            Assert.Equal(new[] { 34, 0 }, vm.AxisParameters.Select(p => p.AxisNo));
            Assert.Equal("推料轴", vm.AxisParameters[0].Description);
            Assert.Equal("Aux", vm.AxisParameters[0].Group);
            Assert.Equal("AxisYK_Ethercat", vm.AxisParameters[0].Type);
            await vm.ConnectCommand.ExecuteAsync(null);
            Assert.Equal(new[] { "X", "Y", "Z" }, vm.Axes.Select(p => p.AxisId));
            vm.SelectedAxis = vm.Axes[1];
            service.Save([new() { AxisNo = 7, AxisName = "Changed", Type = "EtelAxis" }]);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Equal("Changed", Assert.Single(vm.AxisParameters).AxisName);
            Assert.Null(vm.SelectedAxis);
            Assert.Equal(new[] { "X", "Y", "Z" }, vm.Axes.Select(axis => axis.AxisId));
            File.WriteAllText(service.ConfigPath, "broken");
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(vm.AxisParameters);
            Assert.NotEmpty(vm.ConfigurationMessage);
            Assert.Equal("broken", File.ReadAllText(service.ConfigPath));
            Assert.Null(vm.SelectedAxis);
            Assert.Equal(new[] { "X", "Y", "Z" }, vm.Axes.Select(axis => axis.AxisId));
        }
        finally { await session.ShutdownAsync(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Parameters_MissingEmptyAndDuplicateFilesDoNotCreateOrReplaceConfiguration()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-parameters-invalid-" + Guid.NewGuid().ToString("N"));
        var service = new AxisConfigService(directory);
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new AxisControlViewModel(session, service);
            Assert.Empty(vm.AxisParameters);
            Assert.NotEmpty(vm.ConfigurationMessage);
            Assert.False(File.Exists(service.ConfigPath));
            service.Save([]);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(vm.AxisParameters);
            Assert.NotEmpty(vm.ConfigurationMessage);
            service.Save([new() { AxisNo = 1, AxisName = "A", Type = "EtelAxis" }, new() { AxisNo = 1, AxisName = "B", Type = "EtelAxis" }]);
            var original = File.ReadAllText(service.ConfigPath);
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Empty(vm.AxisParameters);
            Assert.NotEmpty(vm.ConfigurationMessage);
            Assert.Equal(original, File.ReadAllText(service.ConfigPath));
        }
        finally { await session.ShutdownAsync(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
    [Fact]
    public async Task Page_RendersReadOnlyParametersAtNarrowAndWideWidths()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "axis-parameters-ui-" + Guid.NewGuid().ToString("N"));
            var service = new AxisConfigService(directory);
            service.Save([new() { AxisNo = 34, AxisName = "AngleCorrectionPusher", Description = "角度修正推料轴", Group = "Main", Type = "AxisYK_Ethercat" }]);
            var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
            using var vm = new AxisControlViewModel(session, service);
            try
            {
                var view = new Pages.Views.AxisControlView { DataContext = vm };
                var window = new System.Windows.Window { Content = view, Width = 720, Height = 600, Opacity = 0, ShowInTaskbar = false };
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
                window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
                Exception? error = null;
                window.Loaded += (_, _) =>
                {
                    try
                    {
                        var grid = (System.Windows.Controls.DataGrid)view.FindName("AxisParametersGrid");
                        foreach (var width in new[] { 720, 1120 })
                        {
                            window.Width = width; window.UpdateLayout();
                            Assert.True(grid.IsReadOnly);
                            Assert.False(grid.CanUserAddRows);
                            Assert.Equal(10, grid.Columns.Count);
                            Assert.Single(grid.Items.Cast<object>());
                            Assert.True(grid.ActualWidth > 0);
                            var row = (System.Windows.Controls.DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);
                            Assert.Equal("34", ((System.Windows.Controls.TextBlock)grid.Columns[0].GetCellContent(row)).Text);
                            Assert.Equal("AngleCorrectionPusher", ((System.Windows.Controls.TextBlock)grid.Columns[1].GetCellContent(row)).Text);
                            Assert.Equal("轴编号", ((System.Windows.Controls.TextBlock)grid.Columns[0].Header).Text);
                        }
                        grid.SelectedIndex = 0;
                        Assert.Null(vm.SelectedAxis);
                        Assert.Equal("AngleCorrectionPusher", vm.SelectedConfiguredAxis!.AxisName);
                        grid.UpdateLayout();
                        var selectedRow = (System.Windows.Controls.DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(0);
                        Assert.Equal("#FFD7A33D", ((System.Windows.Media.SolidColorBrush)selectedRow.BorderBrush).Color.ToString());
                    }
                    catch (Exception exception) { error = exception; }
                    finally { window.Close(); }
                };
                window.ShowDialog();
                if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            }
            finally { session.DetachNotifications(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        });
    }

}
