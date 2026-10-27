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
