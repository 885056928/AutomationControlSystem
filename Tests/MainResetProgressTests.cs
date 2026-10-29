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
    public async Task Reset_DefaultChildrenCompleteAndDismissalFinishesEachRequest()
    {
        using var vm = Create();
        try
        {
            await vm.InitializeMotionAsync();
            var main = (MainModule)vm.Modules[ModuleNames.MainModule];
            var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
            for (var cycle = 1; cycle <= 2; cycle++)
            {
                var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnMessageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName == nameof(vm.ResetDialogMessage) &&
                        vm.ResetDialogMessage == Language.Services.LanguageManager.GetString("Module_ResetCompleted"))
                    {
                        shown.TrySetResult();
                    }
                }
                vm.PropertyChanged += OnMessageChanged;
                try
                {
                    var reset = command.ExecuteAsync("Reset");
                    Assert.True(vm.IsResetting);
                    Assert.False(command.CanExecute("Reset"));
                    Assert.False(command.CanExecute("Start"));
                    await command.ExecuteAsync("Reset");
                    await shown.Task.WaitAsync(TimeSpan.FromSeconds(8));
                    Assert.True(vm.IsResetting);
                    Assert.False(reset.IsCompleted);
                    Assert.Equal(cycle, main.HomeCompletionCount);
                    Assert.Equal(ModuleState.HomingCompleted, main.State);
                    Assert.All(main.Modules.Values, module =>
                    {
                        Assert.Equal(ModuleState.HomingCompleted, module.State);
                        Assert.Equal(cycle, module.HomeCompletionCount);
                    });
                    vm.DismissResetCompletion();
                    await reset.WaitAsync(TimeSpan.FromSeconds(1));
                    Assert.False(vm.IsResetting);
                    Assert.True(command.CanExecute("Reset"));
                }
                finally
                {
                    vm.PropertyChanged -= OnMessageChanged;
                }
            }
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task ClosingDuringSuccessNotice_CancelsDisplayDelayAndPreservesCompletedHome()
    {
        using var vm = Create();
        try
        {
            await vm.InitializeMotionAsync();
            var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            vm.PropertyChanged += OnMessageChanged;
            try
            {
                var reset = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand).ExecuteAsync("Reset");
                await shown.Task.WaitAsync(TimeSpan.FromSeconds(8));
                await vm.ShutdownMotionAsync().WaitAsync(TimeSpan.FromSeconds(2));
                await reset;
                Assert.False(vm.IsResetting);
                Assert.Equal(1, vm.Modules[ModuleNames.MainModule].HomeCompletionCount);
            }
            finally
            {
                vm.PropertyChanged -= OnMessageChanged;
            }
            void OnMessageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName == nameof(vm.ResetDialogMessage) &&
                    vm.ResetDialogMessage == Language.Services.LanguageManager.GetString("Module_ResetCompleted"))
                    shown.TrySetResult();
            }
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

    [Fact]
    public async Task Completion_WaitsForDialogClosureInsteadOfAnIndependentTimer()
    {
        using var vm = Create();
        try
        {
            await vm.InitializeMotionAsync();
            var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            vm.PropertyChanged += OnStateChanged;
            try
            {
                var reset = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand).ExecuteAsync("Reset");
                await completed.Task.WaitAsync(TimeSpan.FromSeconds(8));
                // 窗口尚未显示时不应在 ViewModel 内提前倒计时关闭。
                await Task.Delay(TimeSpan.FromSeconds(3.2));
                Assert.True(vm.IsResetCompleted);
                Assert.False(reset.IsCompleted);
            }
            finally
            {
                vm.PropertyChanged -= OnStateChanged;
            }
            void OnStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName == nameof(vm.IsResetCompleted) && vm.IsResetCompleted) completed.TrySetResult();
            }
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
