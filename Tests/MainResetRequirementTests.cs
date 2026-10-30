using Common.Mvvm;
using Main.ViewModels;
using Motion.Models;
using Motion.Services;
using RunTimeData.Services;

namespace Tests;

public sealed class MainResetRequirementTests
{
    [Fact]
    public async Task Startup_RejectsStartUntilResetSuccessfullyCompletes()
    {
        using var vm = Create();
        try
        {
            var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
            Assert.False(command.CanExecute("Start"));
            await vm.InitializeMotionAsync();
            Assert.True(command.CanExecute("Reset"));
            Assert.False(command.CanExecute("Start"));
            await command.ExecuteAsync("Start");
            Assert.False(vm.IsRunActive);
            Assert.Equal(ModuleState.Idle, vm.Modules[ModuleNames.MainModule].State);
            await MainResetTestHelper.CompleteResetAsync(vm);
            Assert.True(command.CanExecute("Start"));
            await command.ExecuteAsync("Start");
            Assert.True(vm.IsRunActive);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task FailedSecondReset_RevokesPreviousResetSuccess()
    {
        using var vm = Create();
        try
        {
            await vm.InitializeMotionAsync();
            await MainResetTestHelper.CompleteResetAsync(vm);
            var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
            Assert.True(command.CanExecute("Start"));
            var reset = command.ExecuteAsync("Reset");
            Assert.True(vm.IsResetting);
            var main = vm.Modules[ModuleNames.MainModule];
            await main.ExitAsync();
            await reset.WaitAsync(TimeSpan.FromSeconds(3));
            main.Initialize();
            Assert.True(vm.IsStartupReady);
            Assert.False(command.CanExecute("Start"));
            await command.ExecuteAsync("Start");
            Assert.False(vm.IsRunActive);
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

/// <summary>测试通过实际回零命令取得启动条件，不绕过生产代码中的复位限制。</summary>
internal static class MainResetTestHelper
{
    public static async Task CompleteResetAsync(MainViewModel vm)
    {
        var main = vm.Modules[ModuleNames.MainModule];
        var baseline = main.HomeCompletionCount;
        vm.PropertyChanged += OnResetCompleted;
        try
        {
            await Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand).ExecuteAsync("Reset")
                .WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(main.HomeCompletionCount > baseline);
            Assert.Equal(ModuleState.HomingCompleted, main.State);
        }
        finally
        {
            vm.PropertyChanged -= OnResetCompleted;
        }

        void OnResetCompleted(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(vm.IsResetCompleted) && vm.IsResetCompleted) vm.DismissResetCompletion();
        }
    }
}
