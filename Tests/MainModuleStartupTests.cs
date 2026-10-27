using Main.ViewModels;
using Motion.Models;
using Motion.Services;
using RunTimeData.Services;

namespace Tests;

/// <summary>验证主窗口启动、关闭及无设备场景中的业务模块生命周期，不连接真实设备。</summary>
public sealed class MainModuleStartupTests
{
    [Theory]
    [InlineData("engineer", true)]
    [InlineData("operator", false)]
    public async Task DisplayReadiness_WaitsForInitializationAndPreservesRolePermissions(string user, bool canOperate)
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate(user, "123456"));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var controller = new ConfiguredMotionControllerTests.RecordingController("Offline") { ConnectRelease = release };
        using var vm = new MainViewModel(user, users, null, null, null,
            new MotionControlManager(controller, new RuntimeDataStore()));
        try
        {
            var initialization = vm.InitializeMotionAsync();
            await controller.ConnectEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(vm.IsStartupReady);
            Assert.False(vm.SpecialActionCommand.CanExecute("Reset"));
            Assert.False(vm.SpecialActionCommand.CanExecute("Start"));
            release.TrySetResult();
            await initialization;
            Assert.True(vm.IsStartupReady);
            Assert.Equal(canOperate, vm.SpecialActionCommand.CanExecute("Reset"));
            Assert.Equal(canOperate, vm.SpecialActionCommand.CanExecute("Start"));
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
        Assert.False(vm.IsStartupReady);
    }

    [Fact]
    public async Task ClosingDuringConnect_DoesNotStartModulesOrReconnect()
    {
        var controller = new ConfiguredMotionControllerTests.RecordingController("Test") { BlockConnect = true };
        using var vm = Create(controller);
        try
        {
            var initialization = vm.InitializeMotionAsync();
            await controller.ConnectEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
            var shutdown = vm.ShutdownMotionAsync();
            Assert.Same(shutdown, vm.ShutdownMotionAsync());
            await shutdown.WaitAsync(TimeSpan.FromSeconds(3));
            await initialization;
            await vm.InitializeMotionAsync();

            Assert.Equal(1, controller.Connects);
            Assert.Equal(1, controller.Disposals);
            Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task CloseBeforeInitialization_NeverConnectsOrStartsModules()
    {
        var controller = new ConfiguredMotionControllerTests.RecordingController("Test");
        using var vm = Create(controller);
        await vm.ShutdownMotionAsync();
        await vm.InitializeMotionAsync();
        Assert.Equal(0, controller.Connects);
        Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
    }

    [Fact]
    public async Task NoConfiguredDevices_StillInitializesMainAndItsNineModules()
    {
        var router = new ConfiguredMotionController(() => []);
        using var vm = new MainViewModel("operator", new FakeUserService(), null, null, null,
            new MotionControlManager(router, new RuntimeDataStore()));
        try
        {
            await vm.InitializeMotionAsync();
            var main = vm.Modules[ModuleNames.MainModule];
            Assert.True(main.IsRunning);
            Assert.Equal(9, main.Modules.Count);
            Assert.All(main.Modules.Values, module => Assert.True(module.IsRunning));
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task ModuleInitializationFailure_IsReportedAndPartiallyStartedThreadsAreReclaimed()
    {
        var controller = new ConfiguredMotionControllerTests.RecordingController("Test");
        using var vm = Create(controller);
        try
        {
            // 第二个一级模块不可初始化，验证此前启动的第一个模块也得到回收。
            await vm.Modules[ModuleNames.MTMeasureHigh].DisposeAsync();
            await vm.InitializeMotionAsync();
            Assert.Contains("MTMeasureHigh", vm.MotionStartupMessage);
            Assert.False(vm.IsStartupReady);
            Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task Shutdown_StopsAllModuleThreadsBeforeDisposingController()
    {
        var controller = new ConfiguredMotionControllerTests.RecordingController("Test");
        using var vm = Create(controller);
        controller.BeforeDispose = () =>
        {
            Assert.True(vm.AreModulesReleased);
            Assert.All(vm.Modules.Values, module => Assert.False(module.IsRunning));
        };
        try
        {
            await vm.InitializeMotionAsync();
            Assert.True(vm.Modules[ModuleNames.MainModule].IsRunning);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
        Assert.Equal(1, controller.Disposals);
    }

    private static MainViewModel Create(ConfiguredMotionControllerTests.RecordingController controller)
    {
        return new MainViewModel("operator", new FakeUserService(), null, null, null,
            new MotionControlManager(controller, new RuntimeDataStore()));
    }
}
