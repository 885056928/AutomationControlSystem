using Motion.Abstractions;

namespace Tests;

/// <summary>验证模块独立线程、循环退出、故障传播和资源释放，不访问真实设备。</summary>
public sealed class ModuleBaseThreadTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task Initialize_CreatesOneBackgroundThreadPerInstanceAndLoopsUntilExit()
    {
        var firstReady = new TaskCompletionSource<(int Id, bool Background)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondReady = new TaskCompletionSource<(int Id, bool Background)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var repeated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        await using var first = new TestModule(_ =>
        {
            firstReady.TrySetResult((Environment.CurrentManagedThreadId, Thread.CurrentThread.IsBackground));
            if (Interlocked.Increment(ref calls) >= 3) repeated.TrySetResult();
        });
        await using var second = new TestModule(_ => secondReady.TrySetResult((Environment.CurrentManagedThreadId, Thread.CurrentThread.IsBackground)));
        Assert.False(first.IsRunning);
        Assert.False(second.IsRunning);
        first.Initialize();
        second.Start();
        var firstThread = await firstReady.Task.WaitAsync(TestTimeout);
        var secondThread = await secondReady.Task.WaitAsync(TestTimeout);
        await repeated.Task.WaitAsync(TestTimeout);
        Assert.NotEqual(firstThread.Id, secondThread.Id);
        Assert.True(firstThread.Background);
        Assert.True(secondThread.Background);
        await first.ExitAsync();
        var afterExit = Volatile.Read(ref calls);
        Assert.False(first.IsRunning);
        Assert.True(second.IsRunning);
        await first.ExitAsync();
        Assert.Equal(afterExit, Volatile.Read(ref calls));
    }

    [Fact]
    public async Task RepeatedStart_DoesNotCreateAnotherThreadAndExitAllowsRestart()
    {
        var entered = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var restarted = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var phase = 0;
        await using var module = new TestModule(token =>
        {
            (Volatile.Read(ref phase) == 0 ? entered : restarted).TrySetResult(Environment.CurrentManagedThreadId);
            token.WaitHandle.WaitOne();
        });
        module.Start();
        var firstId = await entered.Task.WaitAsync(TestTimeout);
        Parallel.For(0, 12, _ => module.Initialize());
        var exit = module.ExitAsync();
        Assert.Same(exit, module.ExitAsync());
        await exit;
        Volatile.Write(ref phase, 1);
        module.Start();
        var secondId = await restarted.Task.WaitAsync(TestTimeout);
        Assert.NotEqual(firstId, secondId);
        await module.ExitAsync();
        Assert.False(module.IsRunning);
    }

    [Fact]
    public async Task Exit_WaitsForInFlightCycleAndBlocksRestartUntilCycleReturns()
    {
        using var release = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var module = new TestModule(_ =>
        {
            entered.TrySetResult();
            if (!release.Wait(TestTimeout)) throw new TimeoutException("Test cycle release missing");
        });
        try
        {
            module.Start();
            await entered.Task.WaitAsync(TestTimeout);
            var exit = module.ExitAsync();
            Assert.False(exit.IsCompleted);
            Assert.True(module.IsRunning);
            Assert.Throws<InvalidOperationException>(module.Start);
            release.Set();
            await exit.WaitAsync(TestTimeout);
            Assert.False(module.IsRunning);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task Fault_StopsLoopAndPreservesOriginalErrorForExitAndMonitoring()
    {
        var error = new InvalidOperationException("module cycle failed");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var module = new TestModule(_ =>
        {
            entered.TrySetResult();
            throw error;
        });
        module.Start();
        await entered.Task.WaitAsync(TestTimeout);
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(module.ExitAsync);
        Assert.Same(error, actual);
        Assert.Same(error, module.LastException);
        Assert.False(module.IsRunning);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await module.DisposeAsync());
        Assert.Throws<ObjectDisposedException>(module.Start);
    }

    [Fact]
    public async Task Cancellation_EndsCooperativelyWithoutRecordingFailure()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var module = new TestModule(token =>
        {
            entered.TrySetResult();
            token.WaitHandle.WaitOne();
            token.ThrowIfCancellationRequested();
        });
        module.Initialize();
        await entered.Task.WaitAsync(TestTimeout);
        await module.ExitAsync().WaitAsync(TestTimeout);
        Assert.False(module.IsRunning);
        Assert.Null(module.LastException);
    }

    [Fact]
    public async Task ExitTimeout_KeepsLiveThreadAndAllowsWaitingAgainAfterCycleReturns()
    {
        using var release = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var module = new TestModule(_ =>
        {
            entered.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(12))) throw new TimeoutException("Test timeout cycle release missing");
        });
        try
        {
            module.Start();
            await entered.Task.WaitAsync(TestTimeout);
            var error = await Assert.ThrowsAsync<TimeoutException>(module.ExitAsync);
            Assert.Contains("5 秒", error.Message);
            Assert.True(module.IsRunning);
            Assert.Throws<InvalidOperationException>(module.Start);
            release.Set();
            await module.ExitAsync().WaitAsync(TestTimeout);
            Assert.False(module.IsRunning);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task CancellationCallbackFailure_IsReportedAfterCycleHasFinished()
    {
        using var callbackEntered = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var error = new InvalidOperationException("cancellation callback failed");
        var module = new TestModule(token =>
        {
            using var registration = token.Register(() =>
            {
                callbackEntered.Set();
                throw error;
            });
            entered.TrySetResult();
            // 保持注册直到回调真正开始，避免退出时提前注销导致回调根本没有执行。
            if (!callbackEntered.Wait(TestTimeout)) throw new TimeoutException("Test cancellation callback did not start");
        });
        module.Start();
        await entered.Task.WaitAsync(TestTimeout);
        var actual = await Assert.ThrowsAsync<AggregateException>(module.ExitAsync);
        Assert.Contains(error, actual.Flatten().InnerExceptions);
        Assert.False(module.IsRunning);
        await Assert.ThrowsAsync<AggregateException>(async () => await module.DisposeAsync());
        await module.DisposeAsync();
    }

    [Fact]
    public async Task RestartAfterFault_ClearsOldErrorAndCreatesCleanLoop()
    {
        var error = new InvalidOperationException("first run failed");
        var failedCycle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var restarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var retry = false;
        var module = new TestModule(token =>
        {
            if (!Volatile.Read(ref retry))
            {
                failedCycle.TrySetResult();
                throw error;
            }
            restarted.TrySetResult();
            token.WaitHandle.WaitOne();
        });
        module.Start();
        await failedCycle.Task.WaitAsync(TestTimeout);
        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(module.ExitAsync));
        Volatile.Write(ref retry, true);
        module.Start();
        await restarted.Task.WaitAsync(TestTimeout);
        Assert.Null(module.LastException);
        await module.DisposeAsync();
        Assert.False(module.IsRunning);
        await module.ExitAsync();
    }

    [Fact]
    public async Task Dispose_BeforeInitializationPreventsLaterStartAndIsRepeatable()
    {
        var module = new TestModule(_ => throw new InvalidOperationException("Should never run"));
        await module.DisposeAsync();
        await module.DisposeAsync();
        Assert.False(module.IsRunning);
        Assert.Throws<ObjectDisposedException>(module.Initialize);
    }

    private sealed class TestModule(Action<CancellationToken> cycle) : ModuleBase
    {
        protected override void ExecuteCycle(CancellationToken cancellationToken) => cycle(cancellationToken);
    }
}
