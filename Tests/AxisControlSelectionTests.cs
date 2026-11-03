using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Motion.Services;
using Motion.Models;
using Pages.ViewModels;
using RunTimeData.Models;
using RunTimeData.Services;

namespace Tests;

public sealed class AxisControlSelectionTests
{
    [Fact]
    public async Task GroupAndGlobalSearch_PreserveStatesAndOnlySelectedMappedAxisCanMove()
    {
        using var files = new AxisControlConfigFixture();
        var controller = new SimulationMotionController([
            new() { AxisId = "X", Position = 12 }, new() { AxisId = "Y", Position = -4, AlarmCode = 42, AlarmMessage = "Drive alarm" }
        ]);
        var session = new MotionControlSessionViewModel(new MotionControlManager(controller, new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new AxisControlViewModel(session, files.Service);
            Assert.Equal(3, vm.ConfiguredAxes.Count);
            Assert.Null(vm.SelectedConfiguredAxis); Assert.False(vm.EnableCommand.CanExecute(null));
            vm.SelectedGroup = vm.Groups.Single(group => group.Value == "A");
            Assert.Equal(new[] { "X", "Unmapped" }, vm.ConfiguredAxes.Select(axis => axis.AxisName));
            await vm.ConnectCommand.ExecuteAsync(null);
            Assert.Equal(12m, vm.ConfiguredAxes[0].Position);
            Assert.Null(vm.ConfiguredAxes[1].Position); Assert.Null(vm.ConfiguredAxes[1].IsEnabled);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes[1];
            Assert.False(vm.EnableCommand.CanExecute(null)); Assert.False(vm.MoveAbsoluteCommand.CanExecute(null));
            Assert.False(File.Exists(Path.Combine(files.Directory, "AxisSpeed", "UnmappedSpeed.json")));
            vm.SearchText = " y ";
            var selected = Assert.Single(vm.ConfiguredAxes);
            Assert.Equal("Y", selected.AxisName); Assert.Equal(-4m, selected.Position);
            Assert.Equal(42, selected.AlarmCode); Assert.Contains("Drive alarm", selected.AlarmText);
            Assert.Null(vm.SelectedConfiguredAxis); // 筛选隐藏原选择后，不能自动把旧命令目标换成另一个轴。
            vm.SelectedConfiguredAxis = selected;
            Assert.Equal("9", vm.SpeedParameters.Single(p => p.Key == "Absolute.Velocity").ValueText);
            await vm.EnableCommand.ExecuteAsync(null);
            vm.RelativeDistance = "2"; vm.Velocity = "5";
            await vm.MoveRelativeCommand.ExecuteAsync(null);
            Assert.Equal(-2m, vm.SelectedAxis!.Position);
            Assert.Equal(12m, session.Snapshot.Axes.Single(axis => axis.AxisId == "X").Position);
            Assert.Equal("Y", vm.SelectedConfiguredAxis!.AxisName);
            Assert.Equal("A", vm.SelectedGroup.Value);
            vm.ClearSearchCommand.Execute(null);
            Assert.Equal(2, vm.ConfiguredAxes.Count); Assert.Null(vm.SelectedConfiguredAxis);
            Assert.False(vm.HomeCommand.CanExecute(null));
        }
        finally { await session.ShutdownAsync(); }
    }

    [Fact]
    public async Task SpeedRead_IsReadOnlyAndCorruptFileDoesNotDisplayOldAxisParameters()
    {
        using var files = new AxisControlConfigFixture();
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new AxisControlViewModel(session, files.Service);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            Assert.Equal(29, vm.SpeedParameters.Count);
            Assert.Equal("7", vm.SpeedParameters.Single(p => p.Key == "Relative.Velocity").ValueText);
            var path = Path.Combine(files.Directory, "AxisSpeed", "YSpeed.json");
            File.WriteAllText(path, "broken");
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "Y");
            Assert.Empty(vm.SpeedParameters); Assert.NotEmpty(vm.SpeedConfigurationMessage);
            Assert.Equal("broken", File.ReadAllText(path));
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "Unmapped");
            Assert.Equal(29, vm.SpeedParameters.Count);
            Assert.False(File.Exists(Path.Combine(files.Directory, "AxisSpeed", "UnmappedSpeed.json")));
            vm.SearchText = "not-found"; Assert.Empty(vm.ConfiguredAxes); Assert.Null(vm.SelectedAxis);
            Assert.Empty(vm.SpeedParameters);
        }
        finally { await session.ShutdownAsync(); }
    }
    [Fact]
    public async Task UnconfirmedOrAmbiguousStates_HidePositionAndBlockMovementUntilRefresh()
    {
        using var files = new AxisControlConfigFixture();
        var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
        try
        {
            using var vm = new AxisControlViewModel(session, files.Service);
            vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
            await vm.ConnectCommand.ExecuteAsync(null); await vm.EnableCommand.ExecuteAsync(null);
            Assert.True(vm.SelectedConfiguredAxis!.IsEnabled);
            await session.ExecuteAsync("AxisControl", _ => Task.FromException<MotionOperationResult>(new IOException("Read failed")));
            Assert.Null(vm.SelectedConfiguredAxis!.Position); Assert.Null(vm.SelectedConfiguredAxis.IsEnabled);
            Assert.False(vm.MoveRelativeCommand.CanExecute(null)); Assert.True(vm.StopCommand.CanExecute(null));
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Equal(0m, vm.SelectedConfiguredAxis!.Position);
            Assert.True(vm.MoveRelativeCommand.CanExecute(null));
            session.Manager.RuntimeDataStore.Publish(session.Snapshot with { Axes = [new() { AxisId = "X" }, new() { AxisId = "x" }] });
            Assert.False(vm.SelectedConfiguredAxis!.IsMapped); Assert.Null(vm.SelectedAxis);
            Assert.False(vm.EnableCommand.CanExecute(null));
        }
        finally { await session.ShutdownAsync(); }
    }

    [Fact]
    public async Task Page_GroupSearchAxisSelectorAndHighlightStayInSync()
    {
        await StaTestRunner.RunAsync(() =>
        {
            using var files = new AxisControlConfigFixture();
            var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), new FakeUserService(), null);
            using var vm = new AxisControlViewModel(session, files.Service);
            Assert.True(vm.ConnectCommand.ExecuteAsync(null).IsCompletedSuccessfully);
            var view = new Pages.Views.AxisControlView { DataContext = vm };
            var window = new System.Windows.Window { Content = view, Width = 1120, Height = 780, Opacity = 0, ShowInTaskbar = false };
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative) });
            window.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
            view.Background = (System.Windows.Media.Brush)window.FindResource("CanvasBrush");
            Exception? error = null;
            window.Loaded += (_, _) =>
            {
                try
                {
                    var groups = (System.Windows.Controls.ComboBox)view.FindName("AxisGroupSelector");
                    var search = (System.Windows.Controls.TextBox)view.FindName("AxisSearchBox");
                    var grid = (System.Windows.Controls.ListBox)view.FindName("AxisCards");
                    groups.SelectedItem = vm.Groups.Single(group => group.Value == "A");
                    groups.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedItemProperty)!.UpdateSource();
                    Assert.Equal(2, grid.Items.Count);
                    search.Text = "Y"; search.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
                    window.UpdateLayout(); Assert.Single(grid.Items.Cast<object>());
                    grid.SelectedItem = vm.ConfiguredAxes[0];
                    grid.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedItemProperty)!.UpdateSource();
                    window.UpdateLayout(); Assert.Equal("Y", vm.SelectedConfiguredAxis!.AxisName);
                    Assert.Same(vm.SelectedConfiguredAxis, grid.SelectedItem);
                    var row = (System.Windows.Controls.ListBoxItem)grid.ItemContainerGenerator.ContainerFromIndex(0);
                    Assert.True(row.IsSelected); Assert.Equal("#FFD32F2F", ((System.Windows.Media.SolidColorBrush)row.BorderBrush).Color.ToString());
                    Assert.Equal("#FFE2E5E8", ((System.Windows.Media.SolidColorBrush)row.Background).Color.ToString());
                    var cardBorder = (System.Windows.Controls.Border)row.Template.FindName("AxisCardBorder", row);
                    Assert.Equal(new System.Windows.CornerRadius(8), cardBorder.CornerRadius);
                    var navigation = (System.Windows.Controls.Grid)view.FindName("AxisNavigation");
                    var workspace = (System.Windows.Controls.Grid)view.FindName("AxisWorkspace");
                    Assert.True(workspace.TranslatePoint(new System.Windows.Point(), view).X > navigation.TranslatePoint(new System.Windows.Point(), view).X);
                    Assert.Equal(3, navigation.RowDefinitions.Count); Assert.Equal(3, workspace.RowDefinitions.Count);
                    Assert.NotNull(view.FindName("PositiveLimitStatus")); Assert.NotNull(view.FindName("OriginStatus"));
                    // 已使能且报警时必须优先显示报警颜色，不能让绿色掩盖报警。
                    session.Manager.RuntimeDataStore.Publish(session.Snapshot with { Axes = [new() { AxisId = "Y", Position = 12, IsEnabled = true, IsHomed = true, IsMoving = true }] });
                    window.UpdateLayout();
                    row = (System.Windows.Controls.ListBoxItem)grid.ItemContainerGenerator.ContainerFromIndex(0);
                    Assert.Equal("#FFDDF1E2", ((System.Windows.Media.SolidColorBrush)row.Background).Color.ToString());
                    Assert.Same(vm.SelectedConfiguredAxis, grid.SelectedItem);
                    Assert.True(row.IsSelected, $"VM={vm.SelectedConfiguredAxis?.AxisName}, selector={grid.SelectedItem}, index={grid.SelectedIndex}");
                    Assert.Equal("#FFD32F2F", ((System.Windows.Media.SolidColorBrush)row.BorderBrush).Color.ToString());
                    session.Manager.RuntimeDataStore.Publish(session.Snapshot with { Axes = [new() { AxisId = "Y", Position = 12, IsEnabled = true, AlarmCode = 42, AlarmMessage = "Drive alarm" }] });
                    window.UpdateLayout();
                    row = (System.Windows.Controls.ListBoxItem)grid.ItemContainerGenerator.ContainerFromIndex(0);
                    Assert.Equal("#FFF7DADA", ((System.Windows.Media.SolidColorBrush)row.Background).Color.ToString());
                    var speeds = (System.Windows.Controls.ComboBox)view.FindName("AxisSpeedGroupSelector");
                    var reference = (System.Windows.Controls.Expander)view.FindName("AxisSpeedReference");
                    reference.IsExpanded = true;
                    speeds.SelectedItem = vm.SpeedGroups.Single(group => group.Value == "Absolute");
                    speeds.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedItemProperty)!.UpdateSource();
                    window.UpdateLayout();
                    var speedGrid = (System.Windows.Controls.DataGrid)view.FindName("AxisSpeedGrid");
                    Assert.True(speedGrid.IsReadOnly); Assert.Equal(7, speedGrid.Items.Count);
                    Assert.True(speedGrid.Columns[0].ActualWidth >= 160, "Speed parameter titles must remain readable.");
                    Assert.Equal("9", vm.VisibleSpeedParameters.First().ValueText);
                    reference.IsExpanded = false;
                    window.UpdateLayout();
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using (var preview = File.Create(Path.Combine(Path.GetTempPath(), "AxisControlPreview.png"))) encoder.Save(preview);
                    window.Width = 720; window.UpdateLayout();
                    Assert.True(grid.ActualWidth > 0); Assert.True(speedGrid.ActualHeight > 0);
                    vm.ClearSearchCommand.Execute(null); window.UpdateLayout();
                    Assert.Equal(2, grid.Items.Count); Assert.Null(grid.SelectedItem); Assert.Empty(speedGrid.Items.Cast<object>());
                    grid.SelectedIndex = 0; window.UpdateLayout();
                    Assert.Equal("X", vm.SelectedConfiguredAxis!.AxisName);
                    vm.SelectedGroup = vm.Groups.Single(group => group.Value is null); window.UpdateLayout();
                    Assert.Equal(3, grid.Items.Count);
                    var firstCard = (System.Windows.Controls.ListBoxItem)grid.ItemContainerGenerator.ContainerFromIndex(0);
                    var secondCard = (System.Windows.Controls.ListBoxItem)grid.ItemContainerGenerator.ContainerFromIndex(1);
                    Assert.True(secondCard.TranslatePoint(new System.Windows.Point(), grid).Y > firstCard.TranslatePoint(new System.Windows.Point(), grid).Y);
                    var log = (System.Windows.Controls.TextBox)view.FindName("AxisLogDisplay");
                    Assert.True(log.IsReadOnly); Assert.Equal(vm.LogText, log.Text);
                }
                catch (Exception exception) { error = exception; }
                finally { window.Close(); }
            };
            window.ShowDialog();
            session.DetachNotifications(); Assert.True(session.ShutdownAsync().IsCompletedSuccessfully);
            if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        });
    }
}

internal sealed class AxisControlConfigFixture : IDisposable
{
    public string Directory { get; } = Path.Combine(Path.GetTempPath(), "axis-control-selection-" + Guid.NewGuid().ToString("N"));
    public AxisConfigService Service { get; }
    public AxisControlConfigFixture()
    {
        Service = new AxisConfigService(Directory);
        Service.Save([
            new() { AxisNo = 0, AxisName = "X", Description = "横向轴", Group = "A", Type = "EtelAxis" },
            new() { AxisNo = 1, AxisName = "Y", Description = "纵向轴", Group = "B", Type = "EtelAxis" },
            new() { AxisNo = 7, AxisName = "Unmapped", Group = "A", Type = "OtherAxis" }
        ]);
        var speeds = new AxisSpeedConfigService(Directory);
        foreach (var axis in Service.Load().Take(2))
        {
            var speed = speeds.Load(axis); speed.Relative.Velocity = 7; speed.Absolute.Velocity = 9; speeds.Save(speed);
        }
    }
    public void Dispose() => System.IO.Directory.Delete(Directory, true);
}
