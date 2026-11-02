using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

public sealed class MainModuleRotationPhaseTests
{
    [Fact]
    public async Task FirstCycle_OnlyRunsAfterRotationAndNewProductionStartsThereAgain()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new ParentModule();
        var first = main.Add<FirstChild>(common);
        var second = main.Add<SecondChild>(common);
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => first.BeforeEntries > 0 || first.AfterEntries > 0);
        Assert.Equal(1, first.AfterEntries);
        Assert.Equal(0, first.BeforeEntries);
        Assert.Equal(0, first.RotationEntries);
        first.AllowAfter = 1;
        await Until(() => first.State == ModuleState.AfterRotationCompleted && second.AfterEntries == 1);
        Assert.Equal(0, first.BeforeEntries);
        main.SetRunPaused(true);
        Assert.True(main.RequestSingleCycle());
        second.AllowAfter = 1;
        await Until(() => main.IsRunPaused);
        Assert.Equal(1, first.StateCompletionCount);
        Assert.Equal(1, second.StateCompletionCount);
        Assert.True(main.EndProduction());
        await Until(() => main.IsIdle && first.IsIdle && second.IsIdle);
        main.SetRunPaused(false);
        main.ChangeState(ModuleState.Rotating);
        await Until(() => first.AfterEntries == 2 && second.AfterEntries == 2);
        Assert.Equal(0, first.BeforeEntries);
        Assert.Equal(0, second.BeforeEntries);
        Assert.Equal(0, first.RotationEntries);
        Assert.Equal(0, second.RotationEntries);
    }

    [Fact]
    public async Task Production_OnlySchedulesMainTowerAndFlipperAndWaitsAtEveryPhase()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new ParentModule();
        var tower = main.Add<MainTowerModule>(common);
        var flipper = main.Add<ControlledFlipper>(common);
        var monitor = main.Add<MonitorModule>(common);
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => flipper.AfterCalls > 0 && tower.State == ModuleState.AfterRotationCompleted);
        Assert.Equal(0, flipper.BeforeCalls);
        Assert.Equal(0, flipper.RotationCalls);
        Assert.True(main.RequestSingleCycle());
        flipper.AllowAfter = true;
        await Until(() => main.IsRunPaused);
        var initialAfterCalls = flipper.AfterCalls;
        flipper.AllowAfter = false;
        main.SetRunPaused(false);
        await Until(() => flipper.BeforeCalls > 0 && tower.State == ModuleState.BeforeRotationCompleted);
        Assert.Equal(ModuleState.Idle, monitor.State);
        Assert.Equal(0, flipper.RotationCalls);
        Assert.Equal(2, tower.StateCompletionCount);
        flipper.AllowBefore = true;
        await Until(() => flipper.RotationCalls > 0 && tower.State == ModuleState.RotationCompleted);
        Assert.Equal(initialAfterCalls, flipper.AfterCalls);
        Assert.Equal(3, tower.StateCompletionCount);
        flipper.AllowRotation = true;
        await Until(() => flipper.AfterCalls > initialAfterCalls && tower.State == ModuleState.AfterRotationCompleted);
        Assert.Equal(4, tower.StateCompletionCount);
        Assert.True(main.RequestSingleCycle());
        flipper.AllowAfter = true;
        await Until(() => main.IsRunPaused);
        Assert.Equal(4, tower.StateCompletionCount);
        Assert.Equal(4, flipper.StateCompletionCount);
        Assert.Equal(ModuleState.AfterRotationCompleted, flipper.State);
        var before = flipper.BeforeCalls;
        Assert.True(main.RequestSingleCycle());
        await Until(() => main.IsRunPaused && flipper.BeforeCalls > before);
        Assert.Equal(7, tower.StateCompletionCount);
        Assert.Equal(7, flipper.StateCompletionCount);
        Assert.Equal(ModuleState.Idle, monitor.State);
        Assert.Equal(0, monitor.StateCompletionCount);
    }

    [Fact]
    public async Task Rotation_WaitsForEveryChildAtEachPhaseThenRepeatsAndContinuesAfterPause()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new ParentModule();
        var first = main.Add<FirstChild>(common);
        var second = main.Add<SecondChild>(common);
        first.AllowAfter = second.AllowAfter = 1;
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => first.BeforeEntries == 1 && second.BeforeEntries == 1);
        first.AllowBefore = 1;
        await Until(() => first.State == ModuleState.BeforeRotationCompleted);
        Assert.Equal(0, first.RotationEntries);
        Assert.Equal(0, second.RotationEntries);
        second.AllowBefore = 1;
        await Until(() => first.RotationEntries == 1 && second.RotationEntries == 1);
        first.AllowRotation = 1;
        await Until(() => first.State == ModuleState.RotationCompleted);
        Assert.Equal(1, first.AfterEntries);
        Assert.Equal(1, second.AfterEntries);
        second.AllowRotation = 1;
        await Until(() => first.AfterEntries == 2 && second.AfterEntries == 2);
        first.AllowAfter = 2;
        await Until(() => first.State == ModuleState.AfterRotationCompleted);
        Assert.Equal(1, first.BeforeEntries);
        Assert.Equal(1, second.BeforeEntries);
        second.AllowAfter = 2;
        await Until(() => first.BeforeEntries == 2 && second.BeforeEntries == 2);

        main.SetRunPaused(true);
        await Until(() => main.PausedCycles >= 3);
        var firstCalls = first.BeforeCalls;
        var secondCalls = second.BeforeCalls;
        first.AllowBefore = second.AllowBefore = 2;
        await Until(() => main.PausedCycles >= 6);
        Assert.Equal(firstCalls, first.BeforeCalls);
        Assert.Equal(secondCalls, second.BeforeCalls);
        Assert.Equal(1, first.RotationEntries);
        Assert.Equal(1, second.RotationEntries);
        main.SetRunPaused(false);
        await Until(() => first.RotationEntries == 2 && second.RotationEntries == 2);
        Assert.Equal(2, first.BeforeEntries);
        Assert.Equal(ModuleState.Rotating, main.State);
        Assert.Equal(0, main.RotationCompletionCount);
        await main.ExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task SingleCycle_WaitsForAllAfterActionsThenPausesOnceAndCanStepAgain()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new ParentModule();
        var first = main.Add<FirstChild>(common);
        var second = main.Add<SecondChild>(common);
        first.AllowBefore = second.AllowBefore = int.MaxValue;
        first.AllowRotation = second.AllowRotation = int.MaxValue;
        first.AllowAfter = int.MaxValue;
        Assert.False(main.RequestSingleCycle());
        main.Initialize();
        Assert.False(main.RequestSingleCycle());
        main.ChangeState(ModuleState.Rotating);
        await Until(() => first.AfterEntries == 1 && second.AfterEntries == 1);
        Assert.True(main.RequestSingleCycle());
        Assert.True(main.IsSingleCyclePending);
        Assert.False(main.RequestSingleCycle());
        Assert.False(main.IsRunPaused);
        second.AllowAfter = 1;
        await Until(() => main.IsRunPaused);
        Assert.False(main.IsSingleCyclePending);
        var pausedCycles = main.PausedCycles;
        await Until(() => main.PausedCycles >= pausedCycles + 3);
        Assert.Equal(0, first.BeforeEntries);
        Assert.Equal(0, second.BeforeEntries);
        Assert.Equal(ModuleState.AfterRotationCompleted, second.State);

        Assert.True(main.RequestSingleCycle());
        await Until(() => first.AfterEntries == 2 && second.AfterEntries == 2);
        Assert.False(main.IsRunPaused);
        second.AllowAfter = 2;
        await Until(() => main.IsRunPaused);
        Assert.Equal(1, first.BeforeEntries);
        Assert.Equal(1, second.BeforeEntries);
        Assert.False(main.IsSingleCyclePending);
        main.SetRunPaused(false);
        second.AllowAfter = int.MaxValue;
        await Until(() => first.BeforeEntries >= 4 && second.BeforeEntries >= 4);
        Assert.False(main.IsRunPaused);
        Assert.False(main.IsSingleCyclePending);
    }

    [Fact]
    public async Task SingleCycle_FromMidPhasePauseKeepsAlreadyCompletedChildActions()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new ParentModule();
        var first = main.Add<FirstChild>(common);
        var second = main.Add<SecondChild>(common);
        first.AllowBefore = int.MaxValue;
        first.AllowRotation = second.AllowRotation = int.MaxValue;
        first.AllowAfter = second.AllowAfter = int.MaxValue;
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => first.State == ModuleState.BeforeRotationCompleted && second.BeforeEntries == 1);
        main.SetRunPaused(true);
        Assert.True(main.RequestSingleCycle());
        second.AllowBefore = int.MaxValue;
        await Until(() => main.IsRunPaused);
        Assert.Equal(ModuleState.AfterRotationCompleted, first.State);
        Assert.Equal(ModuleState.AfterRotationCompleted, second.State);
        Assert.Equal(4, first.StateCompletionCount);
        Assert.Equal(4, second.StateCompletionCount);
    }

    [Fact]
    public async Task Continue_CancelsPendingSingleCycleAndExitCanInterruptItsWait()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new ParentModule();
        var child = main.Add<FirstChild>(common);
        child.AllowBefore = child.AllowRotation = int.MaxValue;
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => child.AfterEntries == 1);
        Assert.True(main.RequestSingleCycle());
        main.SetRunPaused(false);
        Assert.False(main.IsSingleCyclePending);
        child.AllowAfter = int.MaxValue;
        await Until(() => child.AfterEntries >= 3);
        Assert.False(main.IsRunPaused);
        Assert.True(main.RequestSingleCycle());
        await main.ExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(main.IsRunning);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rotation_ReportsStoppedOrFaultedChildAndReleasesAllModules(bool fault)
    {
        var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var main = new ParentModule();
        var child = main.Add<FirstChild>(common);
        child.FailBefore = fault;
        child.AllowAfter = int.MaxValue;
        main.Initialize();
        main.ChangeState(ModuleState.Rotating);
        await Until(() => child.BeforeEntries == 1);
        if (!fault) await child.ExitAsync();
        await Until(() => !main.IsRunning);
        Assert.Contains(child.Name, main.LastException!.Message);
        if (fault) Assert.Same(child.LastException, main.LastException.InnerException);
        Assert.NotNull(await Record.ExceptionAsync(() => main.DisposeAsync().AsTask()));
        Assert.False(child.IsRunning);
        await common.DisposeAsync();
    }

    public sealed class ControlledFlipper : FlipperModule
    {
        private int _beforeCalls, _rotationCalls, _afterCalls;
        public int BeforeCalls => Volatile.Read(ref _beforeCalls);
        public int RotationCalls => Volatile.Read(ref _rotationCalls);
        public int AfterCalls => Volatile.Read(ref _afterCalls);
        public volatile bool AllowBefore, AllowRotation, AllowAfter;

        protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _beforeCalls);
            return AllowBefore;
        }

        protected override bool ExecuteRotation(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _rotationCalls);
            return AllowRotation;
        }

        protected override bool ExecuteAfterRotation(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _afterCalls);
            return AllowAfter;
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    private sealed class ParentModule : MainModule
    {
        private int _pausedCycles;
        public int PausedCycles => Volatile.Read(ref _pausedCycles);
        public T Add<T>(ModuleCollection common) where T : ModuleBase, new() => RegisterModule<T>(common, typeof(T).Name);
        protected override void ExecuteCycle(CancellationToken cancellationToken)
        {
            if (IsRunPaused) Interlocked.Increment(ref _pausedCycles);
        }
    }

    public class FirstChild : MainTowerModule
    {
        private ModuleState? _lastPhase;
        private int _beforeEntries, _rotationEntries, _afterEntries, _beforeCalls;
        public int BeforeCalls => Volatile.Read(ref _beforeCalls);
        public int BeforeEntries => Volatile.Read(ref _beforeEntries);
        public int RotationEntries => Volatile.Read(ref _rotationEntries);
        public int AfterEntries => Volatile.Read(ref _afterEntries);
        public volatile int AllowBefore, AllowRotation, AllowAfter;
        public bool FailBefore;

        protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _beforeCalls);
            Enter(ModuleState.BeforeRotation, ref _beforeEntries);
            if (FailBefore) throw new InvalidOperationException("子模块旋转前失败");
            return AllowBefore >= BeforeEntries;
        }
        protected override bool ExecuteRotation(CancellationToken cancellationToken)
        {
            Enter(ModuleState.Rotating, ref _rotationEntries);
            return AllowRotation >= RotationEntries;
        }
        protected override bool ExecuteAfterRotation(CancellationToken cancellationToken)
        {
            Enter(ModuleState.AfterRotation, ref _afterEntries);
            return AllowAfter >= AfterEntries;
        }
        protected override bool ExecuteIdle(CancellationToken cancellationToken)
        {
            // 新生产可连续两次以旋转后起步，空闲边界应重置测试中的阶段进入计数判定。
            _lastPhase = null;
            return base.ExecuteIdle(cancellationToken);
        }

        private void Enter(ModuleState phase, ref int entries)
        {
            if (_lastPhase == phase) return;
            _lastPhase = phase;
            Interlocked.Increment(ref entries);
        }
    }

    public sealed class SecondChild : FirstChild { }
}
