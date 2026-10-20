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
    public async Task IoHardwareScan_BindsActionsMergesMappingsAndVirtualizesLongLists(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkIoMappingScanTests.MappingSession();
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "IoControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var view = Assert.Single(VisualChildren(window).OfType<IoView>());
                    var scan = (Button)view.FindName("ScanHardwareButton");
                    Assert.Same(vm.IoPage.ScanHardwareCommand, scan.Command);
                    Assert.False(scan.IsEnabled);
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    await vm.IoPage.ScanHardwareCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var list = Assert.IsType<DataGrid>(view.FindName("InputPointsList"));
                    Assert.Equal(16, list.Items.Count);
                    Assert.True(VirtualizingPanel.GetIsVirtualizing(list));
                    Assert.True(list.EnableRowVirtualization);
                    Assert.True(list.EnableColumnVirtualization);
                    Assert.True(list.IsReadOnly);
                    Assert.False(list.AutoGenerateColumns);
                    Assert.Equal(new[] { "字节", "位", "状态", "移除" }, list.Columns.Select(column => column.Header));
                    Assert.True(VisualChildren(list).OfType<DataGridRow>().Count() < list.Items.Count);
                    Assert.Equal(((SolidColorBrush)view.FindResource("TextPrimaryBrush")).Color,
                        ((SolidColorBrush)list.Foreground).Color);
                    Assert.Contains("扫描完成", ((TextBlock)view.FindName("ScanStatusDisplay")).Text);
                    Assert.False(((Button)view.FindName("CancelScanButton")).IsEnabled);
                    Assert.InRange(scan.TranslatePoint(new Point(0, scan.ActualHeight), view).Y, 0, view.ActualHeight);
                    Capture(window, $"yk-tool-io-hardware-scan-{width}.png");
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
    public async Task IoPage_ListsManuallyAddedPointsAndBindsIndividualOutputActions(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var vm = new MainWindowViewModel(new YkIoToolTests.IoSession());
            var window = new MainWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "IoControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(window).OfType<IoView>());
                    var addInput = (Button)page.FindName("AddInputButton");
                    var addOutput = (Button)page.FindName("AddOutputButton");
                    Assert.Same(vm.IoPage.AddInputCommand, addInput.Command);
                    Assert.Same(vm.IoPage.AddOutputCommand, addOutput.Command);
                    Assert.True(addInput.IsEnabled);
                    addInput.Command.Execute(null);
                    addOutput.Command.Execute(null);
                    vm.IoPage.InputByteIndex = "4";
                    vm.IoPage.InputBitOffset = "7";
                    vm.IoPage.OutputByteIndex = "9";
                    vm.IoPage.OutputBitOffset = "2";
                    addInput.Command.Execute(null);
                    addOutput.Command.Execute(null);
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    var updated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var point = vm.IoPage.OutputPoints[1];
                    void OnPointChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                    {
                        if (point.State.HasValue) updated.TrySetResult();
                    }
                    point.PropertyChanged += OnPointChanged;
                    try
                    {
                        if (point.State.HasValue) updated.TrySetResult();
                        await updated.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    }
                    finally
                    {
                        point.PropertyChanged -= OnPointChanged;
                    }
                    await WaitUntilIdle(vm);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var list = Assert.IsType<DataGrid>(page.FindName("OutputPointsList"));
                    Assert.Equal(new[] { "字节", "位", "状态", "切换", "移除" }, list.Columns.Select(column => column.Header));
                    Assert.Equal(2, list.Items.Count);
                    var toggle = Assert.Single(VisualChildren(list).OfType<Button>().Where(button => Equals(button.Content, "切换") && ReferenceEquals(button.DataContext, point)));
                    Assert.Same(point, toggle.CommandParameter);
                    Assert.Same(vm.IoPage.TogglePointOutputCommand, toggle.Command);
                    await vm.IoPage.TogglePointOutputCommand.ExecuteAsync(toggle.CommandParameter);
                    Assert.True(point.State);
                    Assert.False(vm.IoPage.OutputPoints[0].State);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Capture(window, $"yk-tool-manual-io-{width}.png");
                    vm.SelectedMenu = vm.Menus[0];
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "IoControl");
                    Assert.Equal(2, vm.IoPage.OutputPoints.Count);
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
    public async Task PdoSdoPage_BindsCommandsAndKeepsResultsAndActionsVisible(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var vm = new MainWindowViewModel(new YkPdoSdoToolTests.FakeSession());
            var window = new MainWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    vm.SelectedMenu = vm.Menus.Single(item => item.Id == "PdoSdoControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(window).OfType<PdoSdoView>());
                    Assert.Same(vm.PdoSdoPage, page.DataContext);
                    Assert.False(Assert.IsType<Button>(page.FindName("ReadPdoButton")).IsEnabled);
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    vm.PdoSdoPage.PdoWordCount = "2";
                    await vm.PdoSdoPage.ReadPdoCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var result = Assert.IsType<TextBox>(page.FindName("PdoResultDisplay"));
                    Assert.Contains("0xFFFF", result.Text);
                    Assert.True(result.IsReadOnly);
                    Assert.Same(vm.PdoSdoPage.ReadPdoCommand, Assert.IsType<Button>(page.FindName("ReadPdoButton")).Command);
                    Capture(window, $"yk-pdo-{width}.png");
                    vm.PdoSdoPage.SelectedTab = 1;
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var query = Assert.IsType<Button>(page.FindName("QuerySdoButton"));
                    Assert.False(query.IsEnabled);
                    await vm.PdoSdoPage.ReadSdoCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.True(query.IsEnabled);
                    foreach (var name in new[] { "ReadSdoButton", "WriteSdoButton", "QuerySdoButton", "ReadIdleCountButton", "SdoResultDisplay" })
                    {
                        var control = Assert.IsAssignableFrom<FrameworkElement>(page.FindName(name));
                        Assert.True(control.IsVisible);
                        var position = control.TransformToAncestor(page).Transform(new Point());
                        Assert.InRange(position.Y + control.ActualHeight, 0, page.ActualHeight + 1);
                    }
                    Capture(window, $"yk-sdo-{width}.png");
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
                    Assert.Equal(new[] { "系统", "轴控制", "IO控制", "PDO/SDO" }, vm.Menus.Select(item => item.Title));
                    Assert.Equal(4, menu.Items.Count);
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
                    Assert.Single(VisualChildren(container).OfType<PdoSdoView>());
                    Assert.Equal(0, session.Executions);
                    Capture(window, $"yk-tool-full-container-{width}.png");
                    container.SetCurrentValue(ContentControl.ContentProperty, null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Empty(VisualChildren(container).OfType<AxisView>());
                    Assert.Empty(VisualChildren(container).OfType<IoView>());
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
                    Assert.True(coldReset.Focus());
                    await vm.SystemPage.ColdResetCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var dialog = Assert.IsType<WpfControlLibrary.Controls.MessageDialog>(page.FindName("ResetConfirmationPanel"));
                    Assert.True(((Button)dialog.FindName("CancelButton")).IsKeyboardFocused);
                    Assert.Equal(System.Windows.Input.KeyboardNavigationMode.Cycle, System.Windows.Input.KeyboardNavigation.GetTabNavigation(dialog));
                    var prompt = Assert.IsType<TextBlock>(dialog.FindName("MessageText"));
                    Assert.Equal("是否执行冷复位？", prompt.Text);
                    Assert.DoesNotContain(VisualChildren(dialog).OfType<TextBlock>(), text => text.Text.Contains("System.") || text.Text.Contains("delay") || text.Text.Contains("master") || text.Text.Contains("{"));
                    Assert.False(disconnect.IsEnabled);
                    Assert.False(warmReset.IsEnabled);
                    Assert.Equal(0, session.Executions);
                    Capture(window, "yk-tool-system-reset-confirmation.png");
                    vm.SystemPage.CancelCommand.Execute(null);
                    Assert.True(coldReset.IsKeyboardFocused);
                    await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Equal("是否执行热复位？", prompt.Text);
                    Assert.Equal(0, session.Executions);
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
                    // 页面切换保留原模型；位置和状态不会因创建视图而自动读取。
                    vm.AxisPage.AxisIndex = "7";
                    await vm.AxisPage.ReadPositionCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Equal("12.000", vm.AxisPage.CurrentPosition);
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
                    Assert.False(vm.IsConfirmationPending);
                    Assert.True(vm.AxisPage.IsEditable);
                    Capture(window, $"yk-tool-axis-enabled-{width}.png");
                    Assert.Equal(2, session.Executions);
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

    [Theory]
    [InlineData(980, 720)]
    [InlineData(1280, 820)]
    public async Task AxisMotionPage_BindsDiscoverySelectionAndDirectMotion(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkAxisMotionToolTests.AxisSession();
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
                    Assert.Empty(session.Calls);
                    Assert.Same(vm.AxisPage.ReadAllAxesCommand, ((Button)page.FindName("ReadAllAxesButton")).Command);
                    Assert.Same(vm.AxisPage.HomeCommand, ((Button)page.FindName("HomeButton")).Command);
                    Assert.Same(vm.AxisPage.MoveRelativeCommand, ((Button)page.FindName("MoveRelativeButton")).Command);
                    Assert.Same(vm.AxisPage.MoveAbsoluteCommand, ((Button)page.FindName("MoveAbsoluteButton")).Command);
                    Assert.Same(vm.AxisPage.MoveVelocityCommand, ((Button)page.FindName("MoveVelocityButton")).Command);
                    Assert.Same(vm.AxisPage.ReciprocateCommand, ((Button)page.FindName("ReciprocateButton")).Command);
                    await vm.AxisPage.ReadAllAxesCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var selector = Assert.IsType<ComboBox>(page.FindName("AxisNumberSelector"));
                    // 验证顶部控件等高，停止位于下一行，避免布局回归到原来的混排。
                    var readAll = (Button)page.FindName("ReadAllAxesButton");
                    var position = (TextBox)page.FindName("CurrentPositionDisplay");
                    var stop = (Button)page.FindName("StopButton");
                    Assert.True(position.IsReadOnly);
                    Assert.Equal(selector.ActualHeight, readAll.ActualHeight);
                    Assert.Equal(selector.ActualHeight, position.ActualHeight);
                    Assert.True(stop.TranslatePoint(new Point(), page).Y >= selector.TranslatePoint(new Point(), page).Y + selector.ActualHeight);
                    Assert.Equal(new[] { "2", "7", "21" }, selector.Items.Cast<string>());
                    Assert.Equal("2", selector.SelectedItem);
                    selector.IsDropDownOpen = true;
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var popup = Assert.IsType<System.Windows.Controls.Primitives.Popup>(selector.Template.FindName("PART_Popup", selector));
                    var popupBorder = Assert.IsType<Border>(popup.Child);
                    Assert.Equal(selector.ActualWidth, popupBorder.ActualWidth, 1);
                    selector.IsDropDownOpen = false;

                    selector.SelectedItem = "7";
                    await WaitUntilIdle(vm);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.Equal("7", vm.AxisPage.AxisIndex);
                    Assert.Equal("125.500", ((TextBox)page.FindName("CommandPositionDisplay")).Text);
                    Assert.Equal("120.250", position.Text);
                    Assert.Equal("已使能", ((TextBlock)page.FindName("EnabledStatusText")).Text);
                    Assert.Equal("无效", ((TextBlock)page.FindName("HomeSignalStatusText")).Text);
                    Assert.Equal("触发", ((TextBlock)page.FindName("PositiveLimitStatusText")).Text);
                    Assert.Equal("未触发", ((TextBlock)page.FindName("NegativeLimitStatusText")).Text);
                    Assert.Equal("正常", ((TextBlock)page.FindName("AxisAlarmStatusText")).Text);
                    Assert.Equal("报警", ((TextBlock)page.FindName("DriveAlarmStatusText")).Text);
                    foreach (var lampName in new[] { "EnabledStatusLamp", "AxisAlarmStatusLamp" })
                    {
                        var lamp = (System.Windows.Shapes.Ellipse)page.FindName(lampName);
                        Assert.Equal(((SolidColorBrush)page.FindResource("SuccessBrush")).Color, ((SolidColorBrush)lamp.Fill).Color);
                    }
                    foreach (var lampName in new[] { "PositiveLimitStatusLamp", "DriveAlarmStatusLamp" })
                    {
                        var lamp = (System.Windows.Shapes.Ellipse)page.FindName(lampName);
                        Assert.Equal(((SolidColorBrush)page.FindResource("DangerBrush")).Color, ((SolidColorBrush)lamp.Fill).Color);
                    }
                    var readCalls = session.Calls.Count;
                    var tabs = Assert.IsType<TabControl>(page.FindName("MotionTabs"));
                    Assert.Equal(new[] { "回零运动", "相对运动", "绝对运动", "速度运动", "往复运动" }, tabs.Items.Cast<TabItem>().Select(tab => tab.Header));
                    tabs.SelectedIndex = 1;
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var distance = Assert.IsType<TextBox>(page.FindName("RelativeDistanceInput"));
                    Assert.True(distance.Focus());
                    distance.Text = "-5.25";
                    Assert.Equal("-5.25", vm.AxisPage.RelativeDistance);
                    session.NextSnapshotRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await Assert.ThrowsAsync<TimeoutException>(() => session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromMilliseconds(1100)));
                    Assert.True(distance.IsKeyboardFocused);
                    Assert.True(distance.IsEnabled);
                    Capture(window, $"yk-tool-axis-motion-{width}.png");
                    await vm.AxisPage.MoveRelativeCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.False(vm.IsConfirmationPending);
                    Assert.Null(page.FindName("AxisConfirmationPanel"));
                    Assert.Null(page.FindName("AxisCancelButton"));
                    Assert.Null(page.FindName("AxisConfirmButton"));
                    Assert.True(selector.IsEnabled);
                    Assert.True(((Button)page.FindName("StopButton")).IsVisible);
                    Assert.True(((Button)page.FindName("StopButton")).IsEnabled);
                    Assert.Equal(readCalls + 1, session.Calls.Count);
                    Assert.Equal("Axis.MoveRelativeEx", session.Calls.Last().Key);
                    Capture(window, $"yk-tool-axis-motion-direct-{width}.png");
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
    public async Task AxisAutomaticRead_UpdatesWithoutClicksAndStopsWhenHidden()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkAxisMotionToolTests.AxisSession();
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm);
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(window).OfType<AxisView>());
                    Assert.Null(page.FindName("ReadPositionButton"));
                    Assert.Null(page.FindName("ReadStatusButton"));
                    await vm.AxisPage.ReadAllAxesCommand.ExecuteAsync(null);
                    var previousFeedback = vm.StatusMessage;
                    session.CommandPositionResult = "51.5";
                    session.ActualPositionResult = "50.25";
                    session.NextSnapshotRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    // 等待真正由 500ms 计时器发起的读取，不手动执行刷新命令。
                    await session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    await WaitUntilIdle(vm);
                    Assert.Equal("51.500", vm.AxisPage.CommandPosition);
                    Assert.Equal("50.250", vm.AxisPage.CurrentPosition);
                    Assert.Equal(previousFeedback, vm.StatusMessage);
                    var failedRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    void OnReadFailure(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                    {
                        if (vm.StatusMessage.Contains("read failed")) failedRead.TrySetResult();
                    }
                    vm.PropertyChanged += OnReadFailure;
                    try
                    {
                        session.FailOnKey = "Axis.ReadAxisActualPosition";
                        await failedRead.Task.WaitAsync(TimeSpan.FromSeconds(3));
                        await WaitUntilIdle(vm);
                        Assert.Equal("--", vm.AxisPage.CommandPosition);
                        Assert.Equal("--", vm.AxisPage.CurrentPosition);
                        Assert.Equal("未知", vm.AxisPage.DriveAlarmText);
                    }
                    finally
                    {
                        vm.PropertyChanged -= OnReadFailure;
                        session.FailOnKey = null;
                    }
                    session.NextSnapshotRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    await WaitUntilIdle(vm);
                    Assert.Equal("50.250", vm.AxisPage.CurrentPosition);
                    vm.SelectedMenu = vm.Menus[0];
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var hiddenCalls = session.Calls.Count;
                    session.NextSnapshotRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await Assert.ThrowsAsync<TimeoutException>(() => session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromMilliseconds(1100)));
                    Assert.Equal(hiddenCalls, session.Calls.Count);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    await session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    await WaitUntilIdle(vm);
                    await vm.SystemPage.WarmResetCommand.ExecuteAsync(null);
                    Assert.True(vm.IsConfirmationPending);
                    var pendingCalls = session.Calls.Count;
                    session.NextSnapshotRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await Assert.ThrowsAsync<TimeoutException>(() => session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromMilliseconds(1100)));
                    Assert.Equal(pendingCalls, session.Calls.Count);
                    vm.CancelCommand.Execute(null);
                    await session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    await WaitUntilIdle(vm);
                    await vm.SystemPage.DisconnectCommand.ExecuteAsync(null);
                    var disconnectedCalls = session.Calls.Count;
                    session.NextSnapshotRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await Assert.ThrowsAsync<TimeoutException>(() => session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromMilliseconds(1100)));
                    Assert.Equal(disconnectedCalls, session.Calls.Count);
                    Assert.Equal("--", vm.AxisPage.CurrentPosition);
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
    public async Task AxisAutomaticRead_DoesNotOverlapAndShutdownWaitsForActiveRead()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkAxisMotionToolTests.AxisSession();
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm);
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    await vm.AxisPage.ReadAllAxesCommand.ExecuteAsync(null);
                    session.Calls.Clear();
                    session.BlockSnapshot = true;
                    await session.SnapshotEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    Assert.True(vm.IsBusy);
                    Assert.Single(session.Calls);
                    Assert.True(vm.AxisPage.StopCommand.CanExecute(null));
                    await vm.AxisPage.StopCommand.ExecuteAsync(null);
                    Assert.Equal(2u, session.StoppedAxis);
                    // 从真实窗口关闭入口请求退出，正在读取时窗口仍需保留连接并等待。
                    window.Close();
                    Assert.True(vm.IsClosing);
                    Assert.True(window.IsVisible);
                    Assert.True(session.Connected);
                    session.SnapshotRelease.Set();
                }
                catch (Exception error)
                {
                    failure = error;
                    session.SnapshotRelease.Set();
                }
                finally
                {
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            Assert.False(session.Connected);
            Assert.Equal(3, session.Calls.Count);
        });
    }

    [Fact]
    public async Task AxisAutomaticRead_DropdownsRemainOpenAndPollingResumesAfterClosing()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkAxisMotionToolTests.AxisSession();
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm);
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    await vm.AxisPage.ReadAllAxesCommand.ExecuteAsync(null);
                    var page = Assert.Single(VisualChildren(window).OfType<AxisView>());
                    foreach (var name in new[] { "AxisNumberSelector", "VelocityDirectionSelector" })
                    {
                        ((TabControl)page.FindName("MotionTabs")).SelectedIndex = name == "VelocityDirectionSelector" ? 3 : 0;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        var selector = Assert.IsType<ComboBox>(page.FindName(name));
                        selector.BringIntoView();
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        selector.IsDropDownOpen = true;
                        session.NextSnapshotRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        // 跨过两次正常读取间隔，展开列表期间不应有 SDK 轮询打断选择。
                        await Assert.ThrowsAsync<TimeoutException>(() => session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromMilliseconds(1100)));
                        Assert.True(selector.IsDropDownOpen);
                        Assert.True(selector.IsEnabled);
                        selector.IsDropDownOpen = false;
                        await session.NextSnapshotRead.Task.WaitAsync(TimeSpan.FromSeconds(3));
                        await WaitUntilIdle(vm);
                    }
                    var axes = (ComboBox)page.FindName("AxisNumberSelector");
                    axes.SelectedItem = "7";
                    await WaitUntilIdle(vm);
                    Assert.Equal("7", vm.AxisPage.AxisIndex);
                    Assert.Equal("120.250", vm.AxisPage.CurrentPosition);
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
    public async Task AxisMotionTabs_KeepActionsVisibleWhileParametersScroll(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var vm = new MainWindowViewModel(new YkAxisMotionToolTests.AxisSession());
            var window = new MainWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "AxisControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(window).OfType<AxisView>());
                    var tabs = (TabControl)page.FindName("MotionTabs");
                    var keys = new[] { "Home", "Relative", "Absolute", "Velocity", "Reciprocating" };
                    var buttons = new[] { "HomeButton", "MoveRelativeButton", "MoveAbsoluteButton", "MoveVelocityButton", "ReciprocateButton" };
                    for (var index = 0; index < keys.Length; index++)
                    {
                        tabs.SelectedIndex = index;
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        var header = (TabItem)tabs.Items[index];
                        var underline = (Border)header.Template.FindName("SelectedUnderline", header);
                        Assert.Equal(header.ActualWidth, underline.ActualWidth, 1);
                        var focusIndicator = (Border)header.Template.FindName("HeaderFocusIndicator", header);
                        Assert.True(focusIndicator.Margin.Left > 0 && focusIndicator.Margin.Right > 0);
                        var viewport = (ScrollViewer)page.FindName(keys[index] + "ParametersScrollViewer");
                        var action = (Button)page.FindName(buttons[index]);
                        var actionPosition = action.TranslatePoint(new Point(), page);
                        Assert.True(viewport.ViewportHeight >= 120, $"参数可视高度不足：{viewport.ViewportHeight}");
                        Assert.True(viewport.ActualWidth <= tabs.ActualWidth);
                        Assert.True(actionPosition.Y >= 0);
                        Assert.True(actionPosition.Y + action.ActualHeight <= page.ActualHeight + 1);
                        viewport.ScrollToEnd();
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.Equal(actionPosition.Y, action.TranslatePoint(new Point(), page).Y, 1);
                        Assert.True(viewport.ScrollableHeight - viewport.VerticalOffset <= 1);
                    }
                    Assert.True(((TextBlock)page.FindName("MotionHint")).ActualWidth <= page.ActualWidth);
                    Capture(window, $"yk-tool-axis-tabs-layout-{width}.png");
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
    public async Task IoPage_BindsAutomaticStatesAndDirectOutputWithoutClipping(int width, int height)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkIoToolTests.IoSession();
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm) { Width = width, Height = height };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "IoControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(window).OfType<IoView>());
                    Assert.Same(vm.IoPage, page.DataContext);
                    var address = (TextBox)page.FindName("OutputByteIndexInput");
                    address.Focus();
                    await WaitUntilIdle(vm);
                    vm.IoPage.OutputByteIndex = "9";
                    vm.IoPage.OutputBitOffset = "2";
                    vm.IoPage.InputBitOffset = "7";
                    // 实际计时器触发读取，不通过命令手动刷新；点击状态区结束地址编辑。
                    var snapshotReady = WaitForIoSnapshot(vm.IoPage);
                    ((TextBlock)page.FindName("InputStateDisplay")).RaiseEvent(
                        new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                        { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseDownEvent });
                    await snapshotReady;
                    await WaitUntilIdle(vm);
                    Assert.Null(page.FindName("ReadInputButton"));
                    Assert.Null(page.FindName("ReadOutputButton"));
                    var toggle = (Button)page.FindName("ToggleOutputButton");
                    Assert.Same(vm.IoPage.ToggleOutputCommand, toggle.Command);
                    Assert.Equal("ON", ((TextBlock)page.FindName("InputStateDisplay")).Text);
                    Assert.Equal("OFF", ((TextBlock)page.FindName("OutputStateDisplay")).Text);
                    var foreground = ((SolidColorBrush)page.FindResource("TextPrimaryBrush")).Color;
                    foreach (var label in VisualChildren(page).OfType<Label>())
                        Assert.Equal(foreground, ((SolidColorBrush)label.Foreground).Color);
                    foreach (var name in new[] { "InputBitOffsetInput", "OutputBitOffsetInput" })
                        Assert.IsType<TextBox>(page.FindName(name));
                    await vm.IoPage.ToggleOutputCommand.ExecuteAsync(null);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.False(vm.IsConfirmationPending);
                    Assert.Null(page.FindName("IoConfirmationPanel"));
                    Assert.Null(page.FindName("IoConfirmButton"));
                    Assert.Null(page.FindName("IoCancelButton"));
                    Assert.True(((DataGrid)page.FindName("InputPointsList")).ActualHeight > 80);
                    Assert.True(((DataGrid)page.FindName("OutputPointsList")).ActualHeight > 80);
                    Assert.True(toggle.ActualWidth >= 90);
                    var togglePosition = toggle.TranslatePoint(new Point(), page);
                    Assert.True(togglePosition.X + toggle.ActualWidth <= page.ActualWidth + 1);
                    Assert.True(togglePosition.Y + toggle.ActualHeight <= page.ActualHeight + 1);
                    Assert.True(vm.IoPage.OutputState);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Capture(window, $"yk-tool-io-page-{width}.png");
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
    public async Task IoPolling_KeepsEditorsAndButtonEnabledAndAcceptsOneClickDuringRead()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var session = new YkIoToolTests.IoSession { BlockReadKey = "Io.ReadInputBit" };
            var vm = new MainWindowViewModel(session);
            var window = new MainWindow(vm) { Width = 980, Height = 720 };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.SystemPage.ConnectLocalCommand.ExecuteAsync(null);
                    vm.SelectedMenu = vm.Menus.Single(menu => menu.Id == "IoControl");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var page = Assert.Single(VisualChildren(window).OfType<IoView>());
                    var editors = new[] { "InputByteIndexInput", "InputBitOffsetInput", "OutputByteIndexInput", "OutputBitOffsetInput" }
                        .Select(name => (TextBox)page.FindName(name)).ToArray();
                    var toggle = (Button)page.FindName("ToggleOutputButton");
                    var disabledByPolling = 0;
                    void OnEnabledChanged(object sender, DependencyPropertyChangedEventArgs args)
                    {
                        if (args.NewValue is false) disabledByPolling++;
                    }
                    foreach (var editor in editors) editor.IsEnabledChanged += OnEnabledChanged;
                    toggle.IsEnabledChanged += OnEnabledChanged;
                    // 等待真实 500ms 计时器进入阻塞的 SDK 模拟读取，直接检查 WPF 控件状态。
                    await session.ReadEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    Assert.All(editors, editor => Assert.True(editor.IsEnabled));
                    Assert.True(toggle.IsEnabled);
                    Assert.Equal(0, disabledByPolling);
                    Assert.True(editors[0].Focus());
                    editors[0].Text = "4";
                    Assert.True(editors[0].IsKeyboardFocused);
                    Assert.Equal("4", vm.IoPage.InputByteIndex);
                    var execution = vm.IoPage.ToggleOutputCommand.ExecuteAsync(null);
                    Assert.False(execution.IsCompleted);
                    session.ReadRelease.Set();
                    await execution.WaitAsync(TimeSpan.FromSeconds(3));
                    Assert.Equal(1, session.Calls.Count(call => call.Key == "Io.WriteOutputBit"));
                    Assert.True(vm.IoPage.OutputState);
                    Assert.False(session.RequestsOverlapped);
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    session.ReadRelease.Set();
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    /// <summary>等待真实轮询更新两侧快照；设置超时边界，不用固定延时猜测读取已完成。</summary>
    private static async Task WaitForIoSnapshot(IoViewModel page)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (page.InputState.HasValue && page.OutputState.HasValue) ready.TrySetResult();
        }
        page.PropertyChanged += OnChanged;
        try
        {
            if (page.InputState.HasValue && page.OutputState.HasValue) ready.TrySetResult();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally
        {
            page.PropertyChanged -= OnChanged;
        }
    }

    /// <summary>等待模型的实际忙碌状态结束，不用固定延时猜测自动读取完成。</summary>
    private static async Task WaitUntilIdle(MainWindowViewModel model)
    {
        if (!model.IsBusy) return;
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (!model.IsBusy) completed.TrySetResult();
        }
        model.PropertyChanged += OnChanged;
        try
        {
            if (!model.IsBusy) completed.TrySetResult();
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally
        {
            model.PropertyChanged -= OnChanged;
        }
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
