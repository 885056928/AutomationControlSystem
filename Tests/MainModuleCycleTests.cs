using System.Collections.Concurrent;
using Motion.MainModules;
using Motion.Models;

namespace Tests;

/// <summary>验证主模块只分发回零与运行，并沿用基类的阶段完成及切换时序。</summary>
public sealed class MainModuleCycleTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(3);

    [Theory]
    [InlineData(ModuleState.Homing, ModuleState.HomingCompleted, 1)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted, 1)]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotation, 0)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotation, 0)]
    [InlineData(ModuleState.Idle, ModuleState.Idle, 0)]
    [InlineData(ModuleState.HomingCompleted, ModuleState.HomingCompleted, 0)]
    [InlineData(ModuleState.RotationCompleted, ModuleState.RotationCompleted, 0)]
    [InlineData(ModuleState.BeforeRotationCompleted, ModuleState.BeforeRotationCompleted, 0)]
    [InlineData(ModuleState.AfterRotationCompleted, ModuleState.AfterRotationCompleted, 0)]
    [InlineData(ModuleState.IdleCompleted, ModuleState.IdleCompleted, 0)]
    public async Task Loop_OnlyDispatchesHomeAndRun(ModuleState requested, ModuleState expected, int actionCount)
    {
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cycles = 0;
        await using var module = new TestMainModule();
        module.CycleObserved = () =>
        {
            if (Interlocked.Increment(ref cycles) >= 3) observed.TrySetResult();
        };
        module.ChangeState(requested);
        module.Initialize();
        await observed.Task.WaitAsync(TestTimeout);
        await module.ExitAsync();

        Assert.Equal(expected, module.State);
        Assert.Equal(actionCount, module.Actions.Count);
        Assert.All(module.Actions, state => Assert.Equal(requested, state));
    }

    [Fact]
    public async Task RunningLoop_AppliesHomeThenRunRequestsAfterIdle()
    {
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var home = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rotation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var module = new TestMainModule();
        module.CycleObserved = () =>
        {
            if (module.State == ModuleState.Idle) idle.TrySetResult();
            if (module.State == ModuleState.HomingCompleted) home.TrySetResult();
            if (module.State == ModuleState.RotationCompleted) rotation.TrySetResult();
        };
        module.Initialize();
        await idle.Task.WaitAsync(TestTimeout);
        module.ChangeState(ModuleState.Homing);
        await home.Task.WaitAsync(TestTimeout);
        module.ChangeState(ModuleState.Rotating);
        await rotation.Task.WaitAsync(TestTimeout);
        await module.ExitAsync();

        Assert.Equal(new[] { ModuleState.Homing, ModuleState.Rotating }, module.Actions);
        Assert.Null(module.LastException);
    }

    [Fact]
    public async Task ActualHomeFlow_CompletesOnceAndOnlyReentersAfterAnotherRequest()
    {
        var firstCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstParkedCycles = 0;
        var secondParkedCycles = 0;
        await using var module = new ObservedHomeModule();
        module.CycleObserved = () =>
        {
            if (module.State != ModuleState.HomingCompleted) return;
            if (module.HomeCalls == 1 && ++firstParkedCycles >= 3) firstCompleted.TrySetResult();
            if (module.HomeCalls == 2 && ++secondParkedCycles >= 3) secondCompleted.TrySetResult();
        };
        module.ChangeState(ModuleState.Homing);
        module.Initialize();
        await firstCompleted.Task.WaitAsync(TimeSpan.FromSeconds(8));
        Assert.Equal(1, module.HomeCalls);
        Assert.Equal(ModuleState.HomingCompleted, module.State);

        module.ChangeState(ModuleState.Homing);
        await secondCompleted.Task.WaitAsync(TimeSpan.FromSeconds(8));
        Assert.Equal(2, module.HomeCalls);
        Assert.Equal(ModuleState.HomingCompleted, module.State);
        Assert.True(module.IsRunning);
    }

    [Fact]
    public async Task ActualRunFlow_CompletesOnceAndWaitsForAnotherStartRequest()
    {
        await using var module = new ObservedRunModule();
        module.Initialize();
        for (var expected = 1; expected <= 2; expected++)
        {
            var parked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var completedCycles = 0;
            module.CycleObserved = () =>
            {
                if (module.State == ModuleState.RotationCompleted && ++completedCycles >= 3) parked.TrySetResult();
            };
            module.ChangeState(ModuleState.Rotating);
            await parked.Task.WaitAsync(TestTimeout);
            Assert.Equal(expected, module.RunCalls);
            Assert.Equal(ModuleState.RotationCompleted, module.State);
        }
    }

    private sealed class ObservedRunModule : MainModule
    {
        private int _runCalls;
        public int RunCalls => Volatile.Read(ref _runCalls);
        public Action? CycleObserved { get; set; }
        protected override bool ExecuteRotation(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _runCalls);
            return base.ExecuteRotation(cancellationToken);
        }
        protected override void ExecuteCycle(CancellationToken cancellationToken) => CycleObserved?.Invoke();
    }

    /// <summary>调用真实主模块回零实现，仅记录次数并观察后续循环是否保持完成状态。</summary>
    private sealed class ObservedHomeModule : MainModule
    {
        private int _homeCalls;
        public int HomeCalls => Volatile.Read(ref _homeCalls);
        public Action? CycleObserved { get; set; }

        protected override bool ExecuteHome(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _homeCalls);
            return base.ExecuteHome(cancellationToken);
        }

        protected override void ExecuteCycle(CancellationToken cancellationToken) => CycleObserved?.Invoke();
    }

    private sealed class TestMainModule : MainModule
    {
        public ConcurrentQueue<ModuleState> Actions { get; } = new();
        public Action? CycleObserved { get; set; }

        protected override bool ExecuteHome(CancellationToken cancellationToken) => Record(ModuleState.Homing);
        protected override bool ExecuteRotation(CancellationToken cancellationToken) => Record(ModuleState.Rotating);
        protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken) => Record(ModuleState.BeforeRotation);
        protected override bool ExecuteAfterRotation(CancellationToken cancellationToken) => Record(ModuleState.AfterRotation);
        protected override bool ExecuteIdle(CancellationToken cancellationToken) => Record(ModuleState.Idle);
        protected override void ExecuteCycle(CancellationToken cancellationToken) => CycleObserved?.Invoke();

        private bool Record(ModuleState state)
        {
            Actions.Enqueue(state);
            return true;
        }
    }
}
