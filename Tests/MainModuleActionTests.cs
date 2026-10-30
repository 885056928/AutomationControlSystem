using Main.ViewModels;
using Common.Mvvm;
using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using RunTimeData.Services;

namespace Tests;

/// <summary>验证主界面整机复位和开始命令向当前主模块路由，使用离线控制器。</summary>
public sealed class MainModuleActionTests
{
    [Theory]
    [InlineData("Reset", ModuleState.HomingCompleted)]
    [InlineData("Start", ModuleState.Rotating)]
    public async Task AuthorizedButton_RequestsMatchingMainModuleFlow(string action, ModuleState expected)
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        using var vm = Create(users);
        vm.PropertyChanged += OnResetStateChanged;
        try
        {
            Assert.False(vm.SpecialActionCommand.CanExecute(action));
            vm.SpecialActionCommand.Execute(action);
            var main = vm.Modules[ModuleNames.MainModule];
            Assert.Equal(ModuleState.Idle, main.State);
            await vm.InitializeMotionAsync();
            if (action == "Start") await MainResetTestHelper.CompleteResetAsync(vm);

            Assert.True(vm.SpecialActionCommand.CanExecute(action));
            await Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand).ExecuteAsync(action)
                .WaitAsync(TimeSpan.FromSeconds(10));
            await WaitForState(main, expected);
            if (action == "Reset")
                Assert.All(main.Modules.Values, module => Assert.Equal(ModuleState.HomingCompleted, module.State));
            else Assert.True(vm.IsRunActive);
        }
        finally
        {
            vm.PropertyChanged -= OnResetStateChanged;
            await vm.ShutdownMotionAsync();
        }
        void OnResetStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(vm.IsResetCompleted) && vm.IsResetCompleted) vm.DismissResetCompletion();
        }
    }

    [Theory]
    [InlineData("Reset")]
    [InlineData("Start")]
    public async Task MissingPermission_RejectsDirectCommandExecution(string action)
    {
        using var vm = Create(new FakeUserService());
        try
        {
            await vm.InitializeMotionAsync();
            Assert.False(vm.SpecialActionCommand.CanExecute(action));
            vm.SpecialActionCommand.Execute(action);
            Assert.Equal(ModuleState.Idle, vm.Modules[ModuleNames.MainModule].State);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Theory]
    [InlineData("Reset")]
    [InlineData("Start")]
    public async Task ShutdownOrLostPermission_RejectsCommandsEvenWhenCalledDirectly(string action)
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        using var vm = Create(users);
        try
        {
            await vm.InitializeMotionAsync();
            if (action == "Start") await MainResetTestHelper.CompleteResetAsync(vm);
            var previousState = vm.Modules[ModuleNames.MainModule].State;
            Assert.True(vm.SpecialActionCommand.CanExecute(action));
            users.SignOut();
            Assert.False(vm.SpecialActionCommand.CanExecute(action));
            vm.SpecialActionCommand.Execute(action);
            Assert.Equal(previousState, vm.Modules[ModuleNames.MainModule].State);
            await vm.ShutdownMotionAsync();
            Assert.True(users.Authenticate("engineer", "123456"));
            Assert.False(vm.SpecialActionCommand.CanExecute(action));
            vm.SpecialActionCommand.Execute(action);
            Assert.Equal(previousState, vm.Modules[ModuleNames.MainModule].State);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task StoppedMainThread_DisablesBothButtons()
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        using var vm = Create(users);
        try
        {
            await vm.InitializeMotionAsync();
            await vm.Modules[ModuleNames.MainModule].ExitAsync();
            Assert.False(vm.SpecialActionCommand.CanExecute("Reset"));
            Assert.False(vm.SpecialActionCommand.CanExecute("Start"));
            vm.SpecialActionCommand.Execute("Start");
            Assert.Equal(ModuleState.Idle, vm.Modules[ModuleNames.MainModule].State);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task InitializationAndShutdown_NotifyButtonAvailabilityChanges()
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        using var vm = Create(users);
        var availability = new List<bool>();
        vm.SpecialActionCommand.CanExecuteChanged += (_, _) =>
            availability.Add(vm.SpecialActionCommand.CanExecute("Start"));
        try
        {
            await vm.InitializeMotionAsync();
            Assert.DoesNotContain(true, availability);
            await MainResetTestHelper.CompleteResetAsync(vm);
            Assert.Contains(true, availability);
            availability.Clear();
            await vm.ShutdownMotionAsync();
            Assert.Contains(false, availability);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    private static MainViewModel Create(FakeUserService users)
    {
        var controller = new ConfiguredMotionControllerTests.RecordingController("Test");
        return new MainViewModel("engineer", users, null, null, null,
            new MotionControlManager(controller, new RuntimeDataStore()));
    }

    private static async Task WaitForState(ModuleBase module, ModuleState expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        // 状态请求在模块下一轮应用，以有超时的真实状态条件等待，不把延时当完成信号。
        while (module.State != expected) await Task.Delay(10, timeout.Token);
    }
}
