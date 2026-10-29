using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfControlLibrary.Services;
using WpfControlLibrary.Controls;

namespace Tests;

public sealed class TimedMessageDialogTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Information_ClosesOnTimeoutOrButton(bool manual, bool light)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var dialog = CreateDialog(TimeSpan.FromMilliseconds(600));
            dialog.Message = "参数已保存，可继续操作。";
            dialog.Title = "提示";
            dialog.ConfirmText = "关闭";
            var window = CreateWindow(dialog, light);
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    var elapsed = Stopwatch.StartNew();
                    dialog.IsOpen = true;
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.True(dialog.IsVisible);
                    Assert.True(((Button)dialog.FindName("ConfirmButton")).IsVisible);
                    Assert.False(((ProgressBar)dialog.FindName("BusyProgress")).IsVisible);
                    if (!manual)
                    {
                        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(window);
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(bitmap));
                        using var file = System.IO.File.Create(System.IO.Path.Combine(System.IO.Path.GetTempPath(), light ? "timed-dialog-light.png" : "timed-dialog-dark.png"));
                        encoder.Save(file);
                    }
                    if (manual)
                        ((Button)dialog.FindName("ConfirmButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await WaitUntilClosed(dialog);
                    Assert.False(dialog.IsVisible);
                    if (!manual) Assert.True(elapsed.Elapsed >= TimeSpan.FromMilliseconds(500));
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
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Fact]
    public async Task Reopening_StartsANewFullDisplayInterval()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var dialog = CreateDialog(TimeSpan.FromMilliseconds(300));
            var window = CreateWindow(dialog, false);
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    dialog.IsOpen = true;
                    dialog.SetCurrentValue(MessageDialog.IsOpenProperty, false);
                    await Task.Delay(150);
                    dialog.IsOpen = true;
                    await Task.Delay(180);
                    Assert.True(dialog.IsOpen);
                    await WaitUntilClosed(dialog);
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
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Fact]
    public async Task Unloaded_StopsTimerAndReloadRestartsIt()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var dialog = CreateDialog(TimeSpan.FromMilliseconds(200));
            var window = CreateWindow(dialog, false);
            Exception? failure = null;
            var started = false;
            window.ContentRendered += async (_, _) =>
            {
                if (started) return;
                started = true;
                try
                {
                    dialog.IsOpen = true;
                    window.Content = new Grid();
                    await Task.Delay(350);
                    Assert.True(dialog.IsOpen);
                    window.Content = dialog;
                    await WaitUntilClosed(dialog);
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
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task NonPositiveDelay_IsRejected(int milliseconds)
    {
        await StaTestRunner.RunAsync(() =>
            Assert.Throws<ArgumentException>(() => CreateDialog(TimeSpan.FromMilliseconds(milliseconds))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task IndependentWindow_AutoButtonAndWindowCloseAllReleaseTimer(int mode)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var owner = new Window { Width = 640, Height = 360, Content = new Grid() };
            Exception? failure = null;
            owner.ContentRendered += (_, _) =>
            {
                var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                TimedMessageDialog? dialog = null;
                var closedCount = 0;
                timeout.Tick += (_, _) =>
                {
                    failure = new TimeoutException("定时信息窗口未关闭。");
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
                            dialog = Assert.IsType<TimedMessageDialog>(child.Content);
                            dialog.Closed += (_, _) => closedCount++;
                            Assert.Equal("保存成功", dialog.Message);
                            Assert.Equal("关闭", dialog.ConfirmText);
                            Assert.Same(owner, child.Owner);
                            if (mode == 1)
                                ((Button)dialog.FindName("ConfirmButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            if (mode == 2) child.Close();
                        }
                        catch (Exception error)
                        {
                            failure = error;
                            foreach (Window child in owner.OwnedWindows) child.Close();
                        }
                    }));
                    timeout.Start();
                    MessageDialogService.ShowTimedInformation("保存成功",
                        TimeSpan.FromMilliseconds(mode == 0 ? 250 : 10000), "提示", "关闭", owner);
                    Assert.NotNull(dialog);
                    Assert.False(dialog.IsOpen);
                    Assert.Equal(1, closedCount);
                    Assert.Empty(owner.OwnedWindows.Cast<Window>());
                }
                catch (Exception error)
                {
                    failure ??= error;
                }
                finally
                {
                    timeout.Stop();
                    owner.Close();
                }
            };
            owner.ShowDialog();
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Fact]
    public async Task ChangingDelay_RestartsTheDisplayedDialogInterval()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var dialog = CreateDialog(TimeSpan.FromMilliseconds(300));
            var window = CreateWindow(dialog, false);
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    dialog.IsOpen = true;
                    await Task.Delay(150);
                    dialog.AutoCloseDelay = TimeSpan.FromMilliseconds(400);
                    await Task.Delay(220);
                    Assert.True(dialog.IsOpen);
                    await WaitUntilClosed(dialog);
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
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    private static TimedMessageDialog CreateDialog(TimeSpan delay) => new TimedMessageDialog { AutoCloseDelay = delay };

    private static Window CreateWindow(MessageDialog dialog, bool light)
    {
        var window = new Window { Width = 640, Height = 360, Content = dialog };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(light ? "/WpfControlLibrary;component/Themes/IndustrialLightTheme.xaml" : "/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative)
        });
        return window;
    }

    private static async Task WaitUntilClosed(MessageDialog dialog)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (dialog.IsOpen) await Task.Delay(10, timeout.Token);
    }
}
