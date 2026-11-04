using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Motion.Services;
using Pages.ViewModels;
using Pages.Views;
using RunTimeData.Services;

namespace Tests;

/// <summary>使用仿真验证重排和选项卡切换后可以滚动查看停止入口及日志，布局变化不下发运动。</summary>
public sealed class AxisConsoleLayoutTests
{
    [Theory]
    [InlineData("IndustrialTheme.xaml", 1120, false)]
    [InlineData("IndustrialLightTheme.xaml", 560, true)]
    [InlineData("IndustrialTheme.xaml", 340, true)]
    public async Task Console_ReflowsAndKeepsStopAndLogAccessible(string theme, int width, bool compact)
    {
        await ModuleTestViewTests.InWindow(async window =>
        {
            using var files = new AxisControlConfigFixture();
            var users = new FakeUserService();
            users.Authenticate("engineer", "123456");
            var session = new MotionControlSessionViewModel(new MotionControlManager(new SimulationMotionController(), new RuntimeDataStore()), users, null);
            using var vm = new AxisControlViewModel(session, files.Service);
            try
            {
                await vm.ConnectCommand.ExecuteAsync(null);
                vm.SelectedConfiguredAxis = vm.ConfiguredAxes.Single(axis => axis.AxisName == "X");
                vm.RelativeDistance = "2.5";
                window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/WpfControlLibrary;component/Themes/" + theme, UriKind.Relative) });
                window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Language;component/Resources/Strings.zh-CN.xaml", UriKind.Relative) });
                var view = new AxisControlView { DataContext = vm };
                window.Width = width;
                window.Height = 780;
                window.Content = view;
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                window.UpdateLayout();
                var viewport = (ScrollViewer)view.FindName("AxisViewport");
                var workspace = (Grid)view.FindName("AxisWorkspace");
                var tabs = (TabControl)view.FindName("AxisMotionTabs");
                Assert.Equal(5, tabs.Items.Count);
                var stop = (Button)view.FindName("AxisStopButton");
                var log = (TextBox)view.FindName("AxisLogDisplay");
                Assert.Equal(compact ? 1 : 0, Grid.GetRow(workspace));
                Assert.Same(vm.StopCommand, stop.Command);
                var actions = Assert.IsType<WrapPanel>(stop.Parent);
                Assert.Same(stop, actions.Children[0]);
                Assert.Same(vm.EnableCommand, Assert.IsType<Button>(actions.Children[1]).Command);
                Assert.Same(view.FindResource("TextPrimaryBrush"), view.Foreground);
                var operations = vm.OperationLogs.Count;
                foreach (var index in new[] { 0, 1, 2, 3, 4, 0 })
                {
                    tabs.SelectedIndex = index;
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    viewport.ScrollToBottom();
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    var top = log.TranslatePoint(new Point(), view).Y;
                    var viewportTop = viewport.TranslatePoint(new Point(), view).Y;
                    Assert.True(log.ActualHeight >= 80, $"日志高度不足：{log.ActualHeight}");
                    Assert.True(top >= viewportTop - 1, $"日志被上边界裁切：{top} / {viewportTop}");
                    Assert.True(top + log.ActualHeight <= viewportTop + viewport.ActualHeight + 1, "滚动到底部后仍有日志不可见。");
                    stop.BringIntoView();
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    var stopTop = stop.TranslatePoint(new Point(), view).Y;
                    Assert.True(stopTop >= viewportTop - 1);
                    Assert.True(stopTop + stop.ActualHeight <= viewportTop + viewport.ActualHeight + 1);
                    Assert.Equal("X", vm.SelectedConfiguredAxis!.AxisName);
                    Assert.Equal("2.5", vm.RelativeDistance);
                    Assert.Equal(operations, vm.OperationLogs.Count);
                }
            }
            finally
            {
                session.DetachNotifications();
                await session.ShutdownAsync();
            }
        });
    }
}
