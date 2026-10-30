using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Common.Mvvm;
using Language.Services;
using Main.ViewModels;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;
using RunTimeData.Services;

namespace Tests;

public sealed class MainRunStateTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunButton_TracksPauseContinueAndRestoresStartAfterEachRun(bool exercisePause)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var users = new FakeUserService();
            Assert.True(users.Authenticate("engineer", "123456"));
            using var vm = new MainViewModel("engineer", users, null, null, null,
                new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Offline"), new RuntimeDataStore()));
            var button = new Button();
            button.SetBinding(ContentControl.ContentProperty, new Binding(nameof(vm.StartButtonText)));
            var window = new Window { Width = 280, Height = 160, Content = button, DataContext = vm };
            Exception? failure = null;
            window.ContentRendered += async (_, _) =>
            {
                try
                {
                    await vm.InitializeMotionAsync();
                    var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
                    var main = vm.Modules[ModuleNames.MainModule];
                    Assert.Equal(LanguageManager.GetString("Right_Start"), button.Content);
                    for (var count = 1; count <= 2; count++)
                    {
                        if (exercisePause && count == 1)
                        {
                            // 用已有回零阶段占住模块线程，以确定性覆盖“运行已排队但尚未执行”的暂停窗口。
                            main.ChangeState(ModuleState.Homing);
                            await WaitUntil(() => main.Modules.Values.All(module => module.HomeCompletionCount == 1));
                        }
                        await command.ExecuteAsync("Start");
                        Assert.True(vm.IsRunActive);
                        Assert.Equal(LanguageManager.GetString("Right_Pause"), button.Content);
                        Assert.False(command.CanExecute("Reset"));
                        if (exercisePause && count == 1)
                        {
                            await command.ExecuteAsync("Start");
                            Assert.Equal(LanguageManager.GetString("Right_Continue"), button.Content);
                            await WaitUntil(() => main.State == ModuleState.Rotating, 8);
                            Assert.Equal(0, main.RotationCompletionCount);
                            Assert.True(vm.IsRunActive);
                            await command.ExecuteAsync("Start");
                            Assert.Equal(LanguageManager.GetString("Right_Pause"), button.Content);
                        }
                        await WaitUntil(() => !vm.IsRunActive);
                        Assert.Equal(LanguageManager.GetString("Right_Start"), button.Content);
                        Assert.Equal(count, main.RotationCompletionCount);
                        Assert.Equal(ModuleState.RotationCompleted, main.State);
                        Assert.True(command.CanExecute("Reset"));
                    }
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
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        });
    }

    [Fact]
    public async Task CompletedRun_StalePauseClickDoesNotStartAnotherRun()
    {
        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        using var vm = new MainViewModel("engineer", users, null, null, null,
            new MotionControlManager(new ConfiguredMotionControllerTests.RecordingController("Offline"), new RuntimeDataStore()));
        try
        {
            await vm.InitializeMotionAsync();
            var command = Assert.IsType<AsyncRelayCommand>(vm.SpecialActionCommand);
            var main = vm.Modules[ModuleNames.MainModule];
            await command.ExecuteAsync("Start");
            await WaitUntil(() => main.RotationCompletionCount == 1);
            Assert.True(vm.IsRunActive);
            await command.ExecuteAsync("Start");
            Assert.False(vm.IsRunActive);
            Assert.Equal(1, main.RotationCompletionCount);
            Assert.Equal(ModuleState.RotationCompleted, main.State);
            await command.ExecuteAsync("Start");
            Assert.True(vm.IsRunActive);
            await WaitUntil(() => main.RotationCompletionCount == 2);
            await command.ExecuteAsync("Start");
            Assert.False(vm.IsRunActive);
            Assert.Equal(2, main.RotationCompletionCount);
        }
        finally
        {
            await vm.ShutdownMotionAsync();
        }
    }

    [Fact]
    public async Task Pause_FinishesCurrentActionThenWaitsUntilContinueWithoutRestartingFlow()
    {
        using var release = new ManualResetEventSlim(false);
        await using var module = new ControlledRunModule(release);
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pausedCycles = 0;
        module.CycleObserved = () =>
        {
            if (module.IsRunPaused && ++pausedCycles >= 3) paused.TrySetResult();
            if (module.State == ModuleState.RotationCompleted) completed.TrySetResult();
        };
        module.Initialize();
        module.ChangeState(ModuleState.Rotating);
        try
        {
            await module.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            module.SetRunPaused(true);
            Assert.Equal(ModuleState.Rotating, module.State);
            release.Set();
            await paused.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(1, module.Calls);
            Assert.Equal(0, module.RotationCompletionCount);
            module.AllowCompletion = true;
            module.SetRunPaused(false);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Equal(2, module.Calls);
            Assert.Equal(1, module.RotationCompletionCount);
            Assert.False(module.IsRunPaused);
        }
        finally
        {
            release.Set();
        }
    }

    private static async Task WaitUntil(Func<bool> condition, int seconds = 4)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        while (!condition()) await Task.Delay(20, timeout.Token);
    }

    private sealed class ControlledRunModule : MainModule
    {
        public ControlledRunModule(ManualResetEventSlim release) => _release = release;

        private readonly ManualResetEventSlim _release;
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);
        public volatile bool AllowCompletion;
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Action? CycleObserved { get; set; }

        protected override bool ExecuteRotation(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                Entered.TrySetResult();
                _release.Wait(cancellationToken);
            }
            return AllowCompletion;
        }

        protected override void ExecuteCycle(CancellationToken cancellationToken) => CycleObserved?.Invoke();
    }
}
