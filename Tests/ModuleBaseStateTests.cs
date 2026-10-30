using System.Collections.Concurrent;
using Motion.Abstractions;
using Motion.Models;

namespace Tests;

/// <summary>通过专用循环线程验证阶段动作、完成驻留、在途切换及失败边界，不执行设备指令。</summary>
public sealed class ModuleBaseStateTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(3);

    [Theory]
    [InlineData(ModuleState.Homing, ModuleState.HomingCompleted)]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted)]
    [InlineData(ModuleState.Idle, ModuleState.IdleCompleted)]
    public async Task SuccessfulAction_EntersMatchingCompletionAndDoesNotRunAgain(ModuleState active, ModuleState completed)
    {
        var parked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completedCycles = 0;
        await using var module = new StateModule((_, _) => true);
        Assert.Equal(ModuleState.Idle, module.State);
        module.ChangeState(active);
        Assert.Empty(module.Actions);
        module.CycleObserved = current =>
        {
            if (current.State == completed && Interlocked.Increment(ref completedCycles) >= 3) parked.TrySetResult();
        };
        module.Initialize();
        await parked.Task.WaitAsync(TestTimeout);
        Assert.Equal(completed, module.State);
        Assert.Equal(active, Assert.Single(module.Actions));
        Assert.True(module.IsRunning);
    }

    [Fact]
    public async Task IncompleteAction_IsRetriedUntilItsActualCompletion()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        await using var module = new StateModule((_, _) => Interlocked.Increment(ref calls) == 3);
        module.ChangeState(ModuleState.Homing);
        module.CycleObserved = current =>
        {
            if (current.State == ModuleState.HomingCompleted) ready.TrySetResult();
        };
        module.Start();
        await ready.Task.WaitAsync(TestTimeout);
        Assert.Equal(3, Volatile.Read(ref calls));
        Assert.All(module.Actions, state => Assert.Equal(ModuleState.Homing, state));
    }

    [Theory]
    [InlineData(ModuleState.HomingCompleted)]
    [InlineData(ModuleState.BeforeRotationCompleted)]
    [InlineData(ModuleState.RotationCompleted)]
    [InlineData(ModuleState.AfterRotationCompleted)]
    [InlineData(ModuleState.IdleCompleted)]
    public async Task CompletionStates_RemainParkedWithoutStartingAnotherAction(ModuleState state)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ticks = 0;
        await using var module = new StateModule((_, _) => throw new InvalidOperationException("Completed state must not execute an action"));
        module.ChangeState(state);
        module.CycleObserved = _ =>
        {
            if (Interlocked.Increment(ref ticks) >= 3) ready.TrySetResult();
        };
        module.Start();
        await ready.Task.WaitAsync(TestTimeout);
        Assert.Equal(state, module.State);
        Assert.Empty(module.Actions);
    }

    [Fact]
    public async Task StateChangeDuringAction_IsDeferredAndCannotBeLostOrSilentlyReplaced()
    {
        using var release = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var module = new StateModule((state, _) =>
        {
            if (state == ModuleState.Homing)
            {
                entered.TrySetResult();
                if (!release.Wait(TestTimeout)) throw new TimeoutException("Test home release missing");
            }
            return true;
        });
        try
        {
            module.ChangeState(ModuleState.Homing);
            module.CycleObserved = current =>
            {
                if (current.State == ModuleState.BeforeRotationCompleted) finished.TrySetResult();
            };
            module.Start();
            await entered.Task.WaitAsync(TestTimeout);
            module.ChangeState(ModuleState.Homing);
            module.ChangeState(ModuleState.BeforeRotation);
            module.ChangeState(ModuleState.BeforeRotation);
            Assert.Throws<InvalidOperationException>(() => module.ChangeState(ModuleState.Rotating));
            Assert.Equal(ModuleState.Homing, module.State);
            release.Set();
            await finished.Task.WaitAsync(TestTimeout);
            Assert.Equal(new[] { ModuleState.Homing, ModuleState.BeforeRotation }, module.Actions);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task CancellationAfterActionReturns_DoesNotReportCompletion()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var module = new StateModule((_, token) =>
        {
            entered.TrySetResult();
            token.WaitHandle.WaitOne();
            return true;
        });
        module.ChangeState(ModuleState.Homing);
        module.Initialize();
        await entered.Task.WaitAsync(TestTimeout);
        await module.ExitAsync();
        Assert.Equal(ModuleState.Homing, module.State);
        Assert.Null(module.LastException);
    }

    [Fact]
    public async Task FailedAction_StopsThreadAndPreservesActiveStateAndOriginalError()
    {
        var error = new InvalidOperationException("home failed");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var module = new StateModule((_, _) =>
        {
            entered.TrySetResult();
            throw error;
        });
        module.ChangeState(ModuleState.Homing);
        module.Start();
        await entered.Task.WaitAsync(TestTimeout);
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(module.ExitAsync));
        Assert.Equal(ModuleState.Homing, module.State);
        Assert.Same(error, module.LastException);
        Assert.False(module.IsRunning);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await module.DisposeAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExitOrFault_DiscardsPendingStateBeforeRestart(bool fault)
    {
        using var release = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var restarted = new TaskCompletionSource<ModuleState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var error = new InvalidOperationException("first home failed");
        var calls = 0;
        await using var module = new StateModule((state, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.TrySetResult();
                if (!release.Wait(TestTimeout)) throw new TimeoutException("Test restart release missing");
                if (fault) throw error;
                return true;
            }
            restarted.TrySetResult(state);
            token.WaitHandle.WaitOne();
            return false;
        });
        try
        {
            module.ChangeState(ModuleState.Homing);
            module.Start();
            await entered.Task.WaitAsync(TestTimeout);
            module.ChangeState(ModuleState.BeforeRotation);
            var exit = module.ExitAsync();
            release.Set();
            if (fault) Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => exit));
            else await exit;
            module.Start();
            Assert.Equal(ModuleState.Homing, await restarted.Task.WaitAsync(TestTimeout));
            await module.ExitAsync();
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task InvalidOrDisposedStateRequests_AreRejected()
    {
        var module = new StateModule((_, _) => false);
        Assert.Throws<ArgumentOutOfRangeException>(() => module.ChangeState((ModuleState)999));
        Assert.Equal(ModuleState.Idle, module.State);
        await module.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => module.ChangeState(ModuleState.Homing));
    }

    [Theory]
    [InlineData(ModuleState.Homing, ModuleState.HomingCompleted, 1)]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted, 0)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted, 0)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted, 0)]
    [InlineData(ModuleState.Idle, ModuleState.Idle, 0)]
    public async Task DefaultActions_HomeAndRotationPhasesCompleteAutomatically(ModuleState active, ModuleState expected, long completionCount)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ticks = 0;
        await using var module = new UnimplementedModule(() =>
        {
            if (Interlocked.Increment(ref ticks) >= 3) ready.TrySetResult();
        });
        module.ChangeState(active);
        module.Start();
        await ready.Task.WaitAsync(TestTimeout);
        Assert.Equal(expected, module.State);
        Assert.Equal(completionCount, module.HomeCompletionCount);
        Assert.Equal(active == ModuleState.Idle ? 0 : 1, module.StateCompletionCount);
        Assert.Null(module.LastException);
    }

    private sealed class UnimplementedModule(Action observe) : ModuleBase
    {
        protected override void ExecuteCycle(CancellationToken cancellationToken) => observe();
    }

    private sealed class StateModule(Func<ModuleState, CancellationToken, bool> execute) : ModuleBase
    {
        public ConcurrentQueue<ModuleState> Actions { get; } = new();
        public Action<StateModule>? CycleObserved { get; set; }
        protected override bool ExecuteHome(CancellationToken cancellationToken) => RecordAction(ModuleState.Homing, cancellationToken);
        protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken) => RecordAction(ModuleState.BeforeRotation, cancellationToken);
        protected override bool ExecuteRotation(CancellationToken cancellationToken) => RecordAction(ModuleState.Rotating, cancellationToken);
        protected override bool ExecuteAfterRotation(CancellationToken cancellationToken) => RecordAction(ModuleState.AfterRotation, cancellationToken);
        protected override bool ExecuteIdle(CancellationToken cancellationToken) => RecordAction(ModuleState.Idle, cancellationToken);
        protected override void ExecuteCycle(CancellationToken cancellationToken) => CycleObserved?.Invoke(this);

        private bool RecordAction(ModuleState state, CancellationToken token)
        {
            Actions.Enqueue(state);
            return execute(state, token);
        }
    }
}
