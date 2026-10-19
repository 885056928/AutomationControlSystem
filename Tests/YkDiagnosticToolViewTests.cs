using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YK_Ethercat.Tool.ViewModels;
using YK_Ethercat.Tool.Views;

namespace Tests;

public sealed class YkDiagnosticToolViewTests
{
    [Theory]
    [InlineData(980, 720)]
    [InlineData(1280, 820)]
    public async Task Window_OnlyShowsDedicatedPagesAndUsesFullContainerWidth(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkDiagnosticToolTests.FakeSession();
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    var menu = Assert.IsType<ListBox>(window.FindName("NavigationMenu"));
                    Assert.Equal(new[] { "系统", "轴控制" }, vm.Menus.Select(item => item.Title));
                    Assert.Equal(2, menu.Items.Count);
                    var container = Assert.IsType<ContentControl>(window.FindName("PageContainer"));
                    Assert.True(container.ActualWidth > width - 300);
                    Assert.Empty(VisualChildren(window).OfType<GridSplitter>());
                    Assert.Null(window.FindName("LogPanel"));
                    Assert.Single(VisualChildren(container).OfType<SystemView>());
                    foreach (var item in vm.Menus)
                    {
                        menu.SelectedItem = item;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Same(item, container.Content);
                    }
                    Assert.Single(VisualChildren(container).OfType<AxisView>());
                    Assert.Equal(0, session.Executions);
                    Capture(window, $"yk-tool-full-container-{width}.png");
                    container.SetCurrentValue(ContentControl.ContentProperty, null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Empty(VisualChildren(container).OfType<AxisView>());
                    Assert.Empty(VisualChildren(container).OfType<SystemView>());
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Fact]
    public async Task SystemPage_BindsConnectionAndResetActionsAndPreservesStateAcrossNavigation()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkDiagnosticToolTests.FakeSession(); var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm) { Width = 980, Height = 720 };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    var page = Assert.Single(VisualChildren(window).OfType<SystemView>());
                    Assert.Same(vm.SystemPage, Assert.IsType<SystemViewModel>(page.DataContext));
                    var connectLocal = Assert.IsType<Button>(page.FindName("ConnectLocalButton"));
                    var disconnect = Assert.IsType<Button>(page.FindName("DisconnectButton"));
                    Assert.Same(vm.SystemPage.ConnectLocalCommand, connectLocal.Command);
                    Assert.Same(vm.SystemPage.DisconnectCommand, disconnect.Command);
                    Assert.Equal("连接控制器", connectLocal.Content);
                    Assert.Equal("断开控制器", disconnect.Content);
                    // 连接和复位入口常驻；确认按钮仅在待确认时显示。
                    Assert.Equal(4, VisualChildren(page).OfType<Button>().Count(button => button.IsVisible));
                    Assert.Empty(VisualChildren(page).OfType<TextBox>());
                    Assert.True(connectLocal.IsEnabled);
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.True(vm.IsConnected);
                    Assert.False(connectLocal.IsEnabled);
                    Assert.True(disconnect.IsEnabled);
                    var coldReset = Assert.IsType<Button>(page.FindName("ColdResetButton"));
                    var warmReset = Assert.IsType<Button>(page.FindName("WarmResetButton"));
                    Assert.Same(vm.SystemPage.ColdResetCommand, coldReset.Command);
                    Assert.Same(vm.SystemPage.WarmResetCommand, warmReset.Command);
                    Assert.True(coldReset.IsEnabled);
                    await vm.SystemPage.ColdResetCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.True(((Button)page.FindName("ResetCancelButton")).IsKeyboardFocused);
                    Assert.False(disconnect.IsEnabled);
                    Assert.False(warmReset.IsEnabled);
                    Assert.Equal(0, session.Executions);
                    Capture(window, "yk-tool-system-reset-confirmation.png");
                    vm.SystemPage.CancelCommand.Execute(null);
                    await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
                    await vm.SystemPage.ConfirmCommand.ExecuteAsync(null);
                    Assert.Equal("System.SysWarmReset", session.LastKey);
                    Capture(window, "yk-tool-system-connected.png");
                    var systemModel = vm.SystemPage;
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    vm.SelectedMenu = vm.Menus[0];
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    page = Assert.Single(VisualChildren(window).OfType<SystemView>());
                    Assert.Same(systemModel, page.DataContext);
                    Assert.False(((Button)page.FindName("ConnectLocalButton")).IsEnabled);
                    await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.False(vm.IsConnected);
                    Assert.True(((Button)page.FindName("ConnectLocalButton")).IsEnabled);
                    Capture(window, "yk-tool-system-disconnected.png");
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Theory]
    [InlineData(980, 720)]
    [InlineData(1280, 820)]
    public async Task AxisPage_BindsDedicatedModelAndRetainsTargetAtSupportedSizes(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkDiagnosticToolTests.FakeSession();
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(window).OfType<AxisView>());
                    Assert.Same(vm.AxisPage, page.DataContext);
                    Assert.Equal(0, session.Executions);
                    // 当前页面已由用户重建为空布局，验证绑定与模型状态，不依赖旧控件名称。
                    vm.AxisPage.AxisIndex = "7";
                    await vm.AxisPage.ReadPositionCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Equal("12", vm.AxisPage.CurrentPosition);
                    Capture(window, $"yk-tool-axis-{width}.png");
                    vm.SelectedMenu = vm.Menus[0];
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    page = Assert.Single(VisualChildren(window).OfType<AxisView>());
                    Assert.Same(vm.AxisPage, page.DataContext);
                    Assert.Equal("7", Assert.IsType<AxisViewModel>(page.DataContext).AxisIndex);
                    await vm.AxisPage.PowerOnCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.True(vm.AxisPage.IsConfirmationPending);
                    Assert.False(vm.AxisPage.IsEditable);
                    Capture(window, $"yk-tool-axis-confirm-{width}.png");
                    vm.AxisPage.CancelCommand.Execute(null);
                    Assert.Equal(1, session.Executions);
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Fact]
    public async Task AxisView_BindsSharedModelWithoutRelyingOnPageTemplate()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkDiagnosticToolTests.FakeSession();
            var vm = new MainWindowViewModel(session);
            var page = new AxisView();
            var window = new MainWindow(vm) { Content = page };
            Exception? failure = null;
            window.ContentRendered += (_, _) =>
            {
                try
                {
                    Assert.Same(vm.AxisPage, Assert.IsType<AxisViewModel>(page.DataContext));
                    Assert.Equal(0, session.Executions);
                    Assert.False(vm.IsConnected);
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    window.Close();
                }
            };
            window.ShowDialog();
            Assert.Equal(1, session.Disposals);
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    private static void Capture(Window window, string name)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(Path.GetTempPath(), name)); encoder.Save(file);
    }
    private static IEnumerable<DependencyObject> VisualChildren(DependencyObject parent)
    {
        yield return parent;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            foreach (var child in VisualChildren(VisualTreeHelper.GetChild(parent, index))) yield return child;
    }
}
