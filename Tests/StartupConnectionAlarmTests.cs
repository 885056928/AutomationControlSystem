using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hardware.Controllers;
using Main.ViewModels;
using Motion.Models;
using Motion.Services;
using RunTimeData.Services;
using WpfControlLibrary.Controls;
using YK_Ethercat.Controls.Core;
using YKCat2;

namespace Tests;

public sealed class StartupConnectionAlarmTests
{
    [Fact]
    public async Task UnregisteredRuntime_IsCaughtAndDoesNotStartModulesOrEscapeInitialization()
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        var hardware = new MissingServiceHardware();
        var controller = new YkEthercatMotionController(new Dictionary<string, uint> { ["X"] = 0 }, [], hardware);
        var configured = new ConfiguredMotionController(() =>
            [new MotionControllerRegistration("YK_Ethercat", controller, ["X"], [])]);
        using var main = new MainViewModel("engineer", users, null, null, null,
            new MotionControlManager(configured, new RuntimeDataStore()));
        string message;
        try
        {
            await main.InitializeMotionAsync().WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(main.IsStartupReady);
            Assert.All(main.Modules.Values, module => Assert.False(module.IsRunning));
            message = main.MotionStartupMessage;
            Assert.Contains("291", message);
            Assert.Contains("YKCat2服务未注册", message);
        }
        finally
        {
            await main.ShutdownMotionAsync();
        }
        Assert.Equal(1, hardware.Disposals);
        users.SignOut();
        var login = new LoginViewModel(users);
        login.ShowConfigurationError(message);
        Assert.True(login.IsStartupAlarmOpen);
        Assert.Equal(message, login.ErrorMessage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartupAlarm_DisplaysOriginalErrorAndLeavesLoginUsableAfterAcknowledgement(bool light)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var users = new FakeUserService();
            users.SignOut();
            var vm = new LoginViewModel(users);
            var dialog = new MessageDialog { Kind = MessageDialogKind.Error, Title = "初始化失败", ConfirmText = "关闭" };
            dialog.SetBinding(MessageDialog.IsOpenProperty, new Binding(nameof(vm.IsStartupAlarmOpen)) { Mode = BindingMode.OneWay });
            dialog.SetBinding(MessageDialog.MessageProperty, new Binding(nameof(vm.ErrorMessage)));
            dialog.SetBinding(MessageDialog.ConfirmCommandProperty, new Binding(nameof(vm.CloseStartupAlarmCommand)));
            var window = new Window { Width = 640, Height = 360, Content = dialog, DataContext = vm };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri(light ? "/WpfControlLibrary;component/Themes/IndustrialLightTheme.xaml" : "/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Relative)
            });
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    vm.ShowConfigurationError("优易控调用失败：YKM_SysLoadLib，返回码 291：YKCat2服务未注册");
                    await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    Assert.True(dialog.IsVisible);
                    Assert.Contains("291", ((TextBlock)dialog.FindName("MessageText")).Text);
                    Assert.False(vm.LoginCommand.CanExecute(null));
                    var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(window);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var file = System.IO.File.Create(System.IO.Path.Combine(System.IO.Path.GetTempPath(), light ? "startup-service-error-light.png" : "startup-service-error-dark.png")))
                    {
                        encoder.Save(file);
                    }
                    ((Button)dialog.FindName("ConfirmButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.False(dialog.IsOpen);
                    Assert.True(vm.LoginCommand.CanExecute(null));
                    Assert.True(window.IsVisible);
                    Assert.Contains("YKCat2服务未注册", vm.ErrorMessage);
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

    private sealed class MissingServiceHardware : YkEthercatHardware
    {
        public int Disposals;
        public override void ConnectLocal() => throw new YkException("YKM_SysLoadLib", YKE_RESULT_CODE.YKE_RET_YKSRV_NOT_INSTALL);
        public override void Disconnect() { }
        public override void Dispose() => Disposals++;
    }
}
