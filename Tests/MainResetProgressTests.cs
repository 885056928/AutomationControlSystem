using Common.Mvvm;
using Main.ViewModels;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;
using RunTimeData.Services;

namespace Tests;

/// <summary>验证复位等待框跟随本次流程的真实完成结果，并能在退出时及时取消。</summary>
public sealed class MainResetProgressTests
{
    [Fact]
    public async Task Reset_KeepsProgressOpenWhileChildHomeIsNotImplemented()
    {
        using var vm = Create();
        try
        {
            await vm.InitializeMotionAsync();
            var main = (MainModule)vm.Modules[ModuleNames.MainModule];
            var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
            var reset = command.ExecuteAsync("Reset");
            Assert.True(vm.IsResetting);
            Assert.False(command.CanExecute("Reset"));
            Assert.False(command.CanExecute("Start"));
            await command.ExecuteAsync("Reset");
            // 超过原有 5 秒仍需等待真实的子模块完成，不能按计时误报复位成功。
            await Task.Delay(TimeSpan.FromSeconds(5.2));
            Assert.False(reset.IsCompleted);
            Assert.True(vm.IsResetting);
            Assert.Equal(0, main.HomeCompletionCount);
            Assert.Equal(ModuleState.Homing, main.State);
            Assert.All(main.Modules.Values, module => Assert.Equal(ModuleState.Homing, module.State));
            await vm.ShutdownMotionAsync().WaitAsync(TimeSpan.FromSeconds(3));
            await reset;
            Assert.False(vm.IsResetting);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task ClosingDuringReset_CancelsWaitingAndClosesProgressWithoutReportingCompletion()
    {
        using var vm = Create();
        await vm.InitializeMotionAsync();
        var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
        var reset = command.ExecuteAsync("Reset");
        try
        {
            Assert.True(vm.IsResetting);
            await vm.ShutdownMotionAsync().WaitAsync(TimeSpan.FromSeconds(3));
            await reset;
            Assert.False(vm.IsResetting);
            var main = (MainModule)vm.Modules[ModuleNames.MainModule];
            Assert.Equal(0, main.HomeCompletionCount);
            Assert.NotEqual(ModuleState.HomingCompleted, main.State);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task StoppedModule_ClosesProgressAndShowsFailure()
    {
        using var vm = Create();
        try
        {
            await vm.InitializeMotionAsync();
            var reset = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand).ExecuteAsync("Reset");
            Assert.True(vm.IsResetting);
            await vm.Modules[ModuleNames.MainModule].ExitAsync();
            await reset.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.False(vm.IsResetting);
            Assert.Contains(Language.Services.LanguageManager.GetString("Module_ResetStopped"), vm.MotionStartupMessage);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    private static MainViewModel Create()
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        return new MainViewModel("engineer", users, null, null, null,
            new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Offline"), new RuntimeDataStore()));
    }
}
