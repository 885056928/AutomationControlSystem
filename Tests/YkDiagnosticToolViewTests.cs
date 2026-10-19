using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YK_Ethercat.Tool.ViewModels;
using YK_Ethercat.Tool.Views;

namespace Tests;

public sealed class YkDiagnosticToolViewTests
{
    [Theory]
    [InlineData(1280, 820, false)]
    [InlineData(980, 720, true)]
    public async Task Window_LayoutsAndConfirmsWithoutNativeConnection(int width, int height, bool pending)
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
                    Assert.False(vm.IsConnected);
                    var menu = Assert.IsType<ListBox>(window.FindName("NavigationMenu"));
                    Assert.Equal(6, menu.Items.Count);
                    Assert.DoesNotContain(vm.Menus, item => item.Id == "System");
                    var container = Assert.IsType<ContentControl>(window.FindName("PageContainer"));
                    Assert.Same(vm.SelectedMenu, container.Content);
                    var logPanel = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("LogPanel"));
                    Assert.Same(vm, logPanel.DataContext);
                    Assert.True(logPanel.ActualWidth >= 240);
                    Assert.True(logPanel.TransformToAncestor(window).Transform(new Point()).X > container.TransformToAncestor(window).Transform(new Point()).X + container.ActualWidth);
                    var systemPage = Assert.Single(VisualChildren(container).OfType<SystemView>());
                    Assert.Same(vm.SystemPage, Assert.IsType<SystemViewModel>(systemPage.DataContext));
                    Assert.Equal("系统", vm.SelectedMenu.Title);
                    Assert.True(((Button)systemPage.FindName("ConnectLocalButton")).IsEnabled);
                    Assert.Equal(4, VisualChildren(systemPage).OfType<Button>().Count(button => button.IsVisible));
                    Assert.Empty(VisualChildren(systemPage).OfType<TextBox>());
                    Capture(window, $"yk-tool-system-{width}.png");
                    foreach (var group in vm.Groups)
                    {
                        menu.SelectedItem = vm.Menus.Single(item => item.Id == group.Id);
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        var commandPage = Assert.Single(VisualChildren(container).OfType<DiagnosticCommandView>());
                        Assert.Same(vm, commandPage.DataContext);
                        Assert.Same(vm.SelectedMenu, container.Content);
                        Assert.Same(logPanel, window.FindName("LogPanel"));
                        Assert.Single(VisualChildren(window).OfType<TextBox>(), text => text.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path?.Path == "LogText");
                        Assert.All(vm.VisibleCommands, command => Assert.Equal(group.Id, command.Group));
                    }
                    Assert.False(vm.IsConnected); Assert.Equal(0, session.Executions);
                    menu.SelectedItem = vm.Menus.Single(item => item.Id == "Axis");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(container).OfType<DiagnosticCommandView>());
                    if (!pending)
                    {
                        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.ReadAxisActualPosition");
                        vm.ParameterJson = "{\"axisIndex\":7}";
                        vm.SearchText = "ReadAxisActual";
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Equal("{\"axisIndex\":7}", vm.ParameterJson);
                        menu.SelectedItem = vm.Menus[0];
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Single(VisualChildren(container).OfType<SystemView>());
                        menu.SelectedItem = vm.Menus.Single(item => item.Id == "Axis");
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        page = Assert.Single(VisualChildren(container).OfType<DiagnosticCommandView>());
                        Assert.Equal("{\"axisIndex\":7}", vm.ParameterJson);
                        vm.SearchText = "NoSuchDiagnosticCommand";
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Empty(vm.VisibleCommands); Assert.Null(vm.SelectedCommand);
                        Assert.Contains(VisualChildren(page).OfType<TextBlock>(), text => text.IsVisible && text.Text.Contains("没有匹配的指令"));
                        vm.ClearSearchCommand.Execute(null);
                    }
                    if (pending)
                    {
                        await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                        vm.SelectedCommand = vm.Commands.Single(command => command.Key == "Axis.PowerOn");
                        await vm.ExecuteCommand.ExecuteAsync(null);
                        Assert.True(vm.IsConfirmationPending); Assert.Equal(0, session.Executions);
                    }
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    window.UpdateLayout();
                    if (pending) Assert.True(((Button)page.FindName("CancelExecutionButton")).IsKeyboardFocused);
                    var editor = (TextBox)page.FindName("ParameterEditor");
                    var result = (TextBox)page.FindName("ResultViewer");
                    Capture(window, $"yk-tool-editors-{width}.png");
                    Assert.True(editor.ActualWidth > 200, $"编辑区宽度 {editor.ActualWidth}"); Assert.True(editor.ActualHeight > 50, $"编辑区高度 {editor.ActualHeight}");
                    Assert.True(result.ActualWidth > 200); Assert.True(result.IsReadOnly);
                    var selector = (ComboBox)page.FindName("CommandSelector");
                    Assert.Same(vm.SelectedCommand, selector.SelectedItem);
                    if (!pending)
                    {
                        selector.IsDropDownOpen = true;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.True(((Popup)selector.Template.FindName("PART_Popup", selector)).IsOpen);
                        selector.IsDropDownOpen = false;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        window.UpdateLayout();
                        Assert.Contains(VisualChildren(selector).OfType<TextBlock>(), text => text.Text == vm.SelectedCommand!.Key);
                    }
                    Capture(window, $"yk-tool-preview-{width}.png");
                    if (!pending)
                    {
                        container.SetCurrentValue(ContentControl.ContentProperty, null);
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Empty(VisualChildren(container).OfType<DiagnosticCommandView>());
                        Assert.Empty(VisualChildren(container).OfType<SystemView>());
                        Assert.Same(logPanel, window.FindName("LogPanel"));
                        Capture(window, "yk-tool-container-empty.png");
                    }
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
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "Axis");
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

    [Fact]
    public async Task UnifiedLogPanel_PreservesLogsAcrossPagesAndClearsDisplayedContent()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var vm = new MainWindowViewModel(new YkDiagnosticToolTests.FakeSession());
            var window = new MainWindow(vm);
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    var panel = Assert.IsAssignableFrom<FrameworkElement>(window.FindName("LogPanel"));
                    var viewer = Assert.IsType<TextBox>(panel.FindName("LogViewer"));
                    var clear = Assert.IsType<Button>(panel.FindName("ClearLogsButton"));
                    var export = Assert.IsType<Button>(panel.FindName("ExportLogsButton"));
                    Assert.True(viewer.IsReadOnly); Assert.False(clear.IsEnabled); Assert.False(export.IsEnabled);
                    vm.ReportError(new InvalidOperationException("测试日志：" + new string('长', 1500)));
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var snapshot = vm.LogText;
                    Assert.Equal(snapshot, viewer.Text); Assert.True(clear.IsEnabled); Assert.True(export.IsEnabled);
                    foreach (var menu in vm.Menus)
                    {
                        vm.SelectedMenu = menu;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Same(panel, window.FindName("LogPanel")); Assert.Equal(snapshot, viewer.Text);
                    }
                    Capture(window, "yk-tool-unified-logs.png");
                    clear.Command.Execute(clear.CommandParameter);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Empty(vm.Logs); Assert.Equal("", viewer.Text);
                    Assert.False(clear.IsEnabled); Assert.False(export.IsEnabled);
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
    public async Task AxisPage_BindsDedicatedModelAndConfirmsAtSupportedSizes(int width, int height)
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
                    Assert.IsType<TextBox>(page.FindName("AxisIndexEditor"));
                    var status = Assert.IsType<TextBox>(page.FindName("AxisStatusViewer"));
                    Assert.True(status.IsReadOnly);
                    Assert.True(status.ActualWidth > 200);
                    vm.AxisPage.AxisIndex = "7";
                    await vm.AxisPage.ReadPositionCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Equal("12", ((TextBlock)page.FindName("AxisPosition")).Text);
                    Capture(window, $"yk-tool-axis-{width}.png");
                    vm.SelectedMenu = vm.Menus[0];
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    page = Assert.Single(VisualChildren(window).OfType<AxisView>());
                    Assert.Same(vm.AxisPage, page.DataContext);
                    Assert.Equal("7", ((TextBox)page.FindName("AxisIndexEditor")).Text);
                    await vm.AxisPage.PowerOnCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.False(((TextBox)page.FindName("AxisIndexEditor")).IsEnabled);
                    Assert.True(((Button)page.FindName("AxisCancelButton")).IsKeyboardFocused);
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
