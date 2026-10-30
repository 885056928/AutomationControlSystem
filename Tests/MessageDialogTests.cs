using Common.Mvvm;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfControlLibrary.Controls;
using WpfControlLibrary.Services;
using System.Windows.Data;
using Main.ViewModels;
using Motion.Services;
using RunTimeData.Services;

namespace Tests;

public sealed class MessageDialogTests
{
    [Fact]
    public async Task EndFeedingOverlay_EnablesYesWhenOpenedAndSupportsReopening()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var users = new FakeUserService();
            Assert.True(users.Authenticate("engineer", "123456"));
            using var vm = new MainViewModel("engineer", users, null, null, null,
                new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Offline"), new RuntimeDataStore()));
            var dialog = new MessageDialog { Kind = MessageDialogKind.Confirmation, ShowCancelButton = true };
            dialog.SetBinding(MessageDialog.ConfirmCommandProperty, new Binding(nameof(vm.ConfirmEndFeedingCommand)));
            dialog.SetBinding(MessageDialog.CancelCommandProperty, new Binding(nameof(vm.CancelEndFeedingCommand)));
            dialog.SetBinding(MessageDialog.IsOpenProperty, new Binding(nameof(vm.IsEndFeedingConfirmationOpen)) { Mode = BindingMode.OneWay });
            var window = new Window { Width = 680, Height = 520, Content = dialog, DataContext = vm };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.InitializeMotionAsync();
                    await MainResetTestHelper.CompleteResetAsync(vm);
                    var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
                    await command.ExecuteAsync("Start");
                    await command.ExecuteAsync("Start");
                    for (var index = 0; index < 2; index++)
                    {
                        await command.ExecuteAsync("StopFeeding");
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        var confirm = Assert.IsType<Button>(dialog.FindName("ConfirmButton"));
                        Assert.True(dialog.IsOpen);
                        Assert.True(confirm.IsEnabled);
                        confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Assert.False(vm.IsEndFeedingConfirmationOpen);
                        Assert.True(vm.IsRunActive);
                        Assert.True(((Motion.MainModules.MainModule)vm.Modules[Motion.Models.ModuleNames.MainModule]).IsRunPaused);
                    }
                    await command.ExecuteAsync("Start");
                    Assert.False(vm.IsRunActive);
                    Assert.Equal(Language.Services.LanguageManager.GetString("Right_Start"), vm.StartButtonText);
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    await vm.ShutdownMotionAsync();
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Overlay_BindsTextTrapsFocusAndCancelsWithoutExecuting(bool light)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var confirmed = 0;
            var cancelled = 0;
            var source = new Button { Content = "来源" };
            var dialog = new MessageDialog
            {
                Title = "删除确认", Message = new string('参', 1800), Kind = MessageDialogKind.Confirmation,
                ShowCancelButton = true, ConfirmText = "删除记录", CancelText = "保留记录"
            };
            dialog.ConfirmCommand = new RelayCommand(_ => { confirmed++; dialog.IsOpen = false; });
            dialog.CancelCommand = new RelayCommand(_ => { cancelled++; dialog.IsOpen = false; });
            var grid = new Grid(); grid.Children.Add(source); grid.Children.Add(dialog);
            var window = new Window { Width = 680, Height = 520, Content = grid };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(light ? "/WpfControlLibrary;component/Themes/IndustrialLightTheme.xaml" : "/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative)
            });
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    Assert.False(dialog.IsVisible);
                    source.Focus(); dialog.IsOpen = true;
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    var cancel = Assert.IsType<Button>(dialog.FindName("CancelButton"));
                    var confirm = Assert.IsType<Button>(dialog.FindName("ConfirmButton"));
                    Assert.Equal("保留记录", cancel.Content);
                    Assert.Equal("删除记录", confirm.Content);
                    Assert.True(cancel.IsKeyboardFocused);
                    Assert.False(source.Focus());
                    Assert.True(cancel.IsKeyboardFocused);
                    var scroll = Assert.IsType<ScrollViewer>(dialog.FindName("MessageScrollViewer"));
                    Assert.True(scroll.ScrollableHeight > 0);
                    Assert.InRange(confirm.TranslatePoint(new Point(0, confirm.ActualHeight), dialog).Y, 0, dialog.ActualHeight);
                    Capture(window, light ? "message-dialog-light.png" : "message-dialog-dark.png");
                    var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                    cancel.RaiseEvent(key);
                    Assert.True(key.Handled);
                    Assert.Equal(1, cancelled);
                    Assert.Equal(0, confirmed);
                    Assert.False(dialog.IsOpen);
                    Assert.True(source.IsKeyboardFocused);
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
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public async Task Service_ReturnsExplicitChoiceAndUsesSharedControl(int choice, bool threeOptions)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var owner = new Window { Width = 640, Height = 480, Content = new Grid() };
            Exception? failure = null;
            owner.ContentRendered += (_, _) =>
            {
                var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                timeout.Tick += (_, _) =>
                {
                    failure = new TimeoutException("弹窗未返回选择结果。");
                    foreach (Window child in owner.OwnedWindows) child.Close();
                    timeout.Stop();
                };
                try
                {
                    owner.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
                    {
                        try
                        {
                            var child = Assert.Single(owner.OwnedWindows.Cast<Window>());
                            var dialog = Assert.IsType<MessageDialog>(child.Content);
                            Assert.Equal("是否执行？", dialog.Message);
                            Assert.Equal("执行", dialog.ConfirmText);
                            Assert.Equal("返回", dialog.CancelText);
                            Assert.Equal(threeOptions, dialog.ShowNoButton);
                            if (threeOptions)
                            {
                                Assert.Equal("跳过", dialog.NoText);
                                Capture(child, "message-dialog-three-options.png");
                            }
                            if (choice == 3 || !threeOptions && choice == 2) child.Close();
                            else Assert.IsType<Button>(dialog.FindName(choice == 0 ? "ConfirmButton" : threeOptions && choice == 1 ? "NoButton" : "CancelButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        }
                        catch (Exception error)
                        {
                            failure = error;
                            foreach (Window child in owner.OwnedWindows) child.Close();
                        }
                    }));
                    timeout.Start();
                    if (threeOptions)
                        Assert.Equal(choice == 0 ? MessageDialogResult.Yes : choice == 1 ? MessageDialogResult.No : MessageDialogResult.Cancel,
                            MessageDialogService.Choose("是否执行？", "操作确认", "执行", "跳过", "返回", owner));
                    else Assert.Equal(choice == 0, MessageDialogService.Confirm("是否执行？", "操作确认", "执行", "返回", owner));
                }
                catch (Exception error)
                {
                    failure ??= error;
                }
                finally
                {
                    timeout.Stop(); owner.Close();
                }
            };
            owner.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Theory]
    [InlineData(MessageDialogKind.Information)]
    [InlineData(MessageDialogKind.Error)]
    public async Task Notice_UsesOneAcknowledgementAndEscapeCloses(MessageDialogKind kind)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var dialog = new MessageDialog { Kind = kind, Title = "读取结果", Message = "266：库文件不匹配", ConfirmText = "知道了", IsOpen = true };
            var window = new Window { Width = 640, Height = 480, Content = dialog };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.False(((Button)dialog.FindName("CancelButton")).IsVisible);
                    var confirm = (Button)dialog.FindName("ConfirmButton");
                    Assert.Equal("知道了", confirm.Content);
                    Assert.True(confirm.IsKeyboardFocused);
                    Capture(window, "message-dialog-" + kind + ".png");
                    confirm.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                    Assert.False(dialog.IsOpen);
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
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    public async Task ResetProgress_BlocksDismissalAndClosesAfterCompletionOrCancellation(bool light, bool cancel, bool manual)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var users = new FakeUserService();
            Assert.True(users.Authenticate("engineer", "123456"));
            using var vm = new MainViewModel("engineer", users, null, null, null,
                new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Offline"), new RuntimeDataStore()));
            var source = new Button { Content = "整机复位", Command = vm.SpecialActionCommand, CommandParameter = "Reset", Width = 120, Height = 40 };
            var dialog = new MessageDialog { Title = "整机复位", Message = "正在复位…", IsBusy = true };
            dialog.SetBinding(MessageDialog.IsOpenProperty, new Binding("IsResetInProgress") { Mode = BindingMode.OneWay });
            dialog.SetBinding(MessageDialog.MessageProperty, new Binding(nameof(vm.ResetDialogMessage)));
            var grid = new Grid();
            grid.Children.Add(source);
            grid.Children.Add(dialog);
            var completedDialog = new TimedMessageDialog { Title = "整机回零完成", AutoCloseDelay = TimeSpan.FromSeconds(3), FocusReturnTarget = source };
            completedDialog.Closed += (_, _) => vm.DismissResetCompletion();
            completedDialog.SetBinding(MessageDialog.IsOpenProperty, new Binding("IsResetCompleted") { Mode = BindingMode.OneWay });
            completedDialog.SetBinding(MessageDialog.MessageProperty, new Binding(nameof(vm.ResetDialogMessage)));
            grid.Children.Add(completedDialog);
            var window = new Window { Width = 680, Height = 360, Content = grid, DataContext = vm };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(light ? "/WpfControlLibrary;component/Themes/IndustrialLightTheme.xaml" : "/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative)
            });
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.InitializeMotionAsync();
                    source.Focus();
                    vm.SpecialActionCommand.Execute("Reset");
                    Assert.True(vm.IsResetting);
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.True(dialog.IsOpen);
                    Assert.Equal(Language.Services.LanguageManager.GetString("Module_ResetInProgress"), dialog.Message);
                    Assert.True(dialog.IsKeyboardFocused);
                    Assert.False(source.Focus());
                    var progress = Assert.IsType<ProgressBar>(dialog.FindName("BusyProgress"));
                    Assert.True(progress.IsVisible);
                    Assert.True(progress.IsIndeterminate);
                    var confirm = Assert.IsType<Button>(dialog.FindName("ConfirmButton"));
                    Assert.False(confirm.IsVisible);
                    confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), 0, Key.Escape)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                    Assert.True(dialog.IsOpen);
                    Capture(window, light ? "reset-progress-light.png" : "reset-progress-dark.png");
                    var execution = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand).ExecutionTask!;
                    if (cancel)
                    {
                        await vm.ShutdownMotionAsync();
                    }
                    else
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                        while (!completedDialog.IsOpen)
                            await Task.Delay(20, timeout.Token);
                        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        Assert.False(dialog.IsOpen);
                        Assert.True(completedDialog.IsVisible);
                        Assert.Equal(Language.Services.LanguageManager.GetString("Module_ResetCompleted"), completedDialog.Message);
                        Assert.False(execution.IsCompleted);
                        Capture(window, light ? "reset-completed-light.png" : "reset-completed-dark.png");
                        var close = Assert.IsType<Button>(completedDialog.FindName("ConfirmButton"));
                        Assert.True(close.IsVisible);
                        if (manual) close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    await execution.WaitAsync(TimeSpan.FromSeconds(manual ? 1 : 5));
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.False(vm.IsResetting);
                    Assert.False(dialog.IsOpen);
                    Assert.False(completedDialog.IsOpen);
                    Assert.Equal(!cancel, source.IsEnabled);
                    if (!cancel) Assert.True(source.IsKeyboardFocused);
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    await vm.ShutdownMotionAsync();
                    window.Close();
                }
            };
            window.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BusyWindows_ProgressClosesBeforeDistinctCompletionWindowOpens(bool light)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var owner = new Window { Width = 680, Height = 360, Content = new Grid() };
            owner.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(light ? "/WpfControlLibrary;component/Themes/IndustrialLightTheme.xaml" : "/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative)
            });
            Exception? failure = null;
            owner.ContentRendered += (_, _) =>
            {
                Window? progress = null;
                Window? completed = null;
                try
                {
                    progress = MessageDialogService.CreateBusyWindow("正在复位…", "整机复位", owner);
                    var progressClosed = false;
                    progress.Closed += (_, _) => progressClosed = true;
                    progress.Show();
                    var progressDialog = Assert.IsType<MessageDialog>(progress.Content);
                    Assert.True(progressDialog.IsBusy);
                    Assert.True(progressDialog.IsVisible);
                    Assert.True(Assert.IsType<ProgressBar>(progressDialog.FindName("BusyProgress")).IsVisible);
                    Assert.Same(owner, progress.Owner);
                    progress.Close();
                    Assert.True(progressClosed);
                    Assert.False(progress.IsVisible);

                    completed = MessageDialogService.CreateBusyWindow("整机复位完成", "整机复位完成", owner, showProgress: false);
                    completed.Show();
                    Assert.NotSame(progress, completed);
                    Assert.Same(owner, completed.Owner);
                    Assert.Same(completed, Assert.Single(owner.OwnedWindows.Cast<Window>()));
                    Assert.Equal("整机复位完成", Assert.IsType<MessageDialog>(completed.Content).Message);
                    Assert.True(completed.IsVisible);
                    Assert.False(Assert.IsType<ProgressBar>(((MessageDialog)completed.Content).FindName("BusyProgress")).IsVisible);
                    Capture(completed, light ? "reset-completed-window-light.png" : "reset-completed-window-dark.png");
                }
                catch (Exception error)
                {
                    failure = error;
                }
                finally
                {
                    completed?.Close();
                    if (progress?.IsVisible == true) progress.Close();
                    owner.Close();
                }
            };
            owner.ShowDialog();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    private static void Capture(Window window, string fileName)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(Path.GetTempPath(), fileName));
        encoder.Save(file);
    }
}
