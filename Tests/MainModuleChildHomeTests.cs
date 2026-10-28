using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

/// <summary>验证真实主模块回零等待所有直属模块的新一轮完成，而非沿用上次状态。</summary>
public sealed class MainModuleChildHomeTests
{
    [Fact]
    public async Task Home_WaitsForEveryChildAndRequestsAnotherCycle()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new Parent();
        var first = main.Add<FirstChild>(common);
        var second = main.Add<SecondChild>(common);
        main.Initialize();
        for (var cycle = 1; cycle <= 2; cycle++)
        {
            first.AllowCompletion = false;
            second.AllowCompletion = false;
            main.ChangeState(ModuleState.Homing);
            await WaitUntil(() => first.Requests >= cycle && second.Requests >= cycle);
            first.AllowCompletion = true;
            await WaitUntil(() => first.State == ModuleState.HomingCompleted);
            Assert.Equal(ModuleState.Homing, main.State);
            Assert.Equal(cycle - 1, main.HomeCompletionCount);
            if (cycle == 1)
            {
                // 即使超过原有延时，只要一个子模块未完成，主模块仍须保持回零中。
                await Task.Delay(TimeSpan.FromSeconds(5.2));
                Assert.Equal(ModuleState.Homing, main.State);
                Assert.Equal(0, main.HomeCompletionCount);
            }
            second.AllowCompletion = true;
            await WaitUntil(() => main.State == ModuleState.HomingCompleted, 8);
            Assert.Equal(cycle, main.HomeCompletionCount);
        }
    }

    [Fact]
    public async Task Home_CanExitWhileChildrenAreNotComplete()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new Parent();
        var child = main.Add<FirstChild>(common);
        main.Initialize();
        main.ChangeState(ModuleState.Homing);
        await WaitUntil(() => child.Requests == 1);
        await main.ExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(0, main.HomeCompletionCount);
        Assert.NotEqual(ModuleState.HomingCompleted, main.State);
    }

    [Fact]
    public async Task Home_ReportsStoppedChildInsteadOfWaitingForever()
    {
        var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var main = new Parent();
        var child = main.Add<FirstChild>(common);
        main.Initialize();
        await child.ExitAsync();
        main.ChangeState(ModuleState.Homing);
        await WaitUntil(() => !main.IsRunning, 8);
        Assert.Contains(child.Name, main.LastException!.Message);
        Assert.Equal(0, main.HomeCompletionCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => main.DisposeAsync().AsTask());
        await common.DisposeAsync();
    }

    private static async Task WaitUntil(Func<bool> condition, int seconds = 3)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    private sealed class Parent : MainModule
    {
        public T Add<T>(ModuleCollection common) where T : ModuleBase, new()
            => RegisterModule<T>(common, typeof(T).Name);
    }

    public class FirstChild : ModuleBase
    {
        private int _requests;
        private bool _entered;
        public volatile bool AllowCompletion;
        public int Requests => Volatile.Read(ref _requests);

        protected override bool ExecuteHome(CancellationToken cancellationToken)
        {
            if (!_entered)
            {
                _entered = true;
                Interlocked.Increment(ref _requests);
            }
            return AllowCompletion;
        }

        protected override void ExecuteCycle(CancellationToken cancellationToken)
        {
            if (State == ModuleState.HomingCompleted) _entered = false;
        }
    }

    public sealed class SecondChild : FirstChild { }
}
