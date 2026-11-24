using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

public sealed class MainProductionStagesTests
{
    [Fact]
    public async Task WaferHandling_AutomaticAndManualRequestsReachOnlyTheirOwnStations()
    {
        await using var common = new ModuleCollection();
        var wafer = (WaferLoadUnLoad)common[ModuleNames.WaferLoadUnLoad];
        wafer.Initialize();
        var automatic = wafer.Modules[ModuleNames.WaferAutomaticModule];
        var manual = wafer.Modules[ModuleNames.WaferManualModule];
        Assert.Same(common[ModuleNames.AutomaticLoad], automatic.Modules[ModuleNames.AutomaticLoad]);
        Assert.Same(common[ModuleNames.ManualLoad], manual.Modules[ModuleNames.ManualLoad]);

        wafer.ChangeState(ModuleState.Loading);
        await Until(() => wafer.State == ModuleState.LoadingCompleted);
        Assert.Equal(1, common[ModuleNames.AutomaticLoad].StateCompletionCount);
        Assert.Equal(0, common[ModuleNames.AutomaticUnload].StateCompletionCount);
        Assert.Equal(0, manual.StateCompletionCount);

        wafer.ChangeState(ModuleState.Unloading);
        await Until(() => wafer.State == ModuleState.UnloadingCompleted);
        Assert.Equal(1, common[ModuleNames.AutomaticUnload].StateCompletionCount);

        var users = new FakeUserService();
        Assert.True(users.Authenticate("engineer", "123456"));
        using var viewModel = new Pages.ViewModels.ModuleTestViewModel(common, users, () => true);
        viewModel.SelectedModule = manual;
        Assert.True(viewModel.ShowWaferTestControls);
        var command = Assert.IsType<Common.Mvvm.AsyncRelayCommand>(viewModel.TestCommand);
        Assert.False(command.CanExecute(ModuleState.Rotating));
        await command.ExecuteAsync(ModuleState.Loading).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(ModuleState.LoadingCompleted, manual.State);
        Assert.Equal(1, common[ModuleNames.ManualLoad].StateCompletionCount);
        Assert.Equal(0, common[ModuleNames.ManualUnload].StateCompletionCount);
        await command.ExecuteAsync(ModuleState.Unloading).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(ModuleState.UnloadingCompleted, manual.State);
        Assert.Equal(1, common[ModuleNames.ManualUnload].StateCompletionCount);
        Assert.Equal(1, common[ModuleNames.AutomaticLoad].StateCompletionCount);
        Assert.Equal(1, common[ModuleNames.AutomaticUnload].StateCompletionCount);
    }

    [Fact]
    public async Task Checks_MustCompleteBeforeTowerProductionStarts()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new Parent();
        var check = main.Add<GateCheck>(common);
        var tower = main.Add<MainTowerModule>(common);
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => check.Entered || tower.StateCompletionCount > 0);
        Assert.True(check.Entered);
        Assert.Equal(0, tower.StateCompletionCount);
        check.Allow = true;
        await Until(() => tower.StateCompletionCount > 0);
    }

    [Fact]
    public async Task Production_WaitsForAllChecksAndLoadThenUnloadsBeforeBecomingIdle()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new Parent();
        var check = main.Add<GateCheck>(common);
        var last = main.Add<LastGateCheck>(common);
        main.Add<FTMeasureHigh>(common);
        main.Add<MTNozzleCheck>(common);
        var loader = main.Add<GateWafer>(common);
        var tower = main.Add<MainTowerModule>(common);
        main.Add<FlipperModule>(common);
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => check.Entered && last.Entered);
        check.Allow = true;
        await Until(() => check.State == ModuleState.RotationCompleted);
        Assert.Equal(0, loader.LoadCalls);
        last.Allow = true;
        await Until(() => loader.LoadCalls > 0);
        Assert.Equal(0, tower.StateCompletionCount);
        loader.AllowLoad = true;
        await Until(() => tower.StateCompletionCount > 0);
        Assert.Equal(1, check.RotationCompletionCount);
        main.SetRunPaused(true);
        Assert.True(main.EndProduction());
        await Until(() => loader.UnloadCalls > 0);
        Assert.False(main.IsProductionIdle);
        Assert.Equal(0, main.RotationCompletionCount);
        loader.AllowUnload = true;
        await Until(() => main.IsProductionIdle);
        Assert.Equal(1, main.RotationCompletionCount);
        Assert.Equal(2, loader.StateCompletionCount);
        Assert.Null(main.LastProductionError);
    }

    [Fact]
    public async Task CheckFailure_EndsInIdleWithoutLoadingAndNextStartCanRetry()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new Parent();
        var check = main.Add<GateCheck>(common);
        check.Fail = true;
        var loader = main.Add<GateWafer>(common);
        var tower = main.Add<MainTowerModule>(common);
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => main.LastProductionError is not null && main.IsProductionIdle);
        Assert.True(main.IsRunning);
        Assert.Contains(check.Name, main.LastProductionError!.Message);
        Assert.Contains("测高检查失败", main.LastProductionError.Message);
        Assert.Equal(0, loader.LoadCalls);
        Assert.Equal(0, loader.UnloadCalls);
        Assert.Equal(0, tower.StateCompletionCount);
        Assert.Equal(0, main.RotationCompletionCount);
        check.Fail = false;
        check.Allow = true;
        main.SetRunPaused(false);
        main.ChangeState(ModuleState.Rotating);
        await Until(() => loader.LoadCalls > 0);
        Assert.Null(main.LastProductionError);
        Assert.True(check.IsRunning);
    }

    [Fact]
    public async Task PauseDuringLoading_DoesNotStartRotationAndExitCancelsUnfinishedUnload()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new Parent();
        var loader = main.Add<GateWafer>(common);
        var tower = main.Add<MainTowerModule>(common);
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => loader.LoadCalls > 0);
        main.SetRunPaused(true);
        loader.AllowLoad = true;
        Assert.Equal(0, tower.StateCompletionCount);
        Assert.True(main.EndProduction());
        await Until(() => loader.UnloadCalls > 0);
        Assert.Equal(1, tower.StateCompletionCount);
        await main.ExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(main.IsRunning);
        Assert.Equal(0, main.RotationCompletionCount);
        Assert.NotEqual(ModuleState.UnloadingCompleted, loader.State);
    }

    public sealed class LastGateCheck : FTNozzleCheck
    {
        public volatile bool Entered, Allow;
        protected override bool ExecuteRotation(CancellationToken cancellationToken)
        {
            Entered = true;
            return Allow;
        }
    }

    public sealed class GateWafer : WaferLoadUnLoad
    {
        private int _loadCalls, _unloadCalls;
        public int LoadCalls => Volatile.Read(ref _loadCalls);
        public int UnloadCalls => Volatile.Read(ref _unloadCalls);
        public volatile bool AllowLoad, AllowUnload;
        protected override bool ExecuteLoad(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _loadCalls);
            return AllowLoad;
        }
        protected override bool ExecuteUnload(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _unloadCalls);
            return AllowUnload;
        }
    }

    private static async Task Until(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        while (!predicate()) await Task.Delay(10, timeout.Token);
    }

    private sealed class Parent : MainModule
    {
        public T Add<T>(ModuleCollection common) where T : ModuleBase, new() => RegisterModule<T>(common, typeof(T).Name);
    }

    public sealed class GateCheck : MTMeasureHigh
    {
        public volatile bool Entered, Allow, Fail;
        protected override bool ExecuteRotation(CancellationToken cancellationToken)
        {
            Entered = true;
            if (Fail) throw new InvalidOperationException("测高检查失败");
            return Allow;
        }
    }
}
