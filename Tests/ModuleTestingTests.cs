using Common.Models;
using Motion.Abstractions;
using Motion.Models;
using Motion.MainModules;
using Motion.Services;
using Common.Services;
using System.IO;

namespace Tests;

public sealed class ModuleTestingTests
{
    [Fact]
    public void MainMenu_ContainsModuleTestInMotionControl()
    {
        Assert.Contains(AppMenuDefaults.CreateMain().Menus.Single(menu => menu.Name == "MotionControl").Children,
            menu => menu.Name == "ModuleTest");
    }

    [Theory]
    [InlineData(ModuleState.Homing, ModuleState.HomingCompleted)]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted)]
    public async Task PhaseTest_IsIndependentAndCanRepeat(ModuleState phase, ModuleState completed)
    {
        await using var module = new ControlledModule { Allow = true };
        Assert.Throws<InvalidOperationException>(() => module.RequestPhaseTest(phase));
        module.Initialize();
        for (var repetition = 1; repetition <= 2; repetition++)
        {
            var baseline = module.RequestPhaseTest(phase);
            await Until(() => module.StateCompletionCount > baseline && module.State == completed);
            Assert.Equal(repetition, module.Calls);
            Assert.Equal(phase, module.LastPhase);
            Assert.True(module.CanTestPhase);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => module.RequestPhaseTest(ModuleState.Loading));
    }

    [Fact]
    public async Task Cancel_DoesNotCompleteAnInFlightActionAndAllowsAnotherTest()
    {
        using var release = new ManualResetEventSlim();
        await using var module = new ControlledModule { Release = release, Allow = true };
        try
        {
            module.Initialize();
            module.RequestPhaseTest(ModuleState.Rotating);
            await Until(() => module.Calls > 0);
            Assert.Throws<InvalidOperationException>(() => module.RequestPhaseTest(ModuleState.Homing));
            module.CancelPhaseTest();
            Assert.False(module.IsIdle);
            release.Set();
            await Until(() => module.IsIdle && module.CanTestPhase);
            Assert.Equal(0, module.RotationCompletionCount);
            module.RequestPhaseTest(ModuleState.AfterRotation);
            await Until(() => module.State == ModuleState.AfterRotationCompleted);
            Assert.Equal(2, module.Calls);
        }
        finally
        {
            release.Set();
        }
    }

    [Theory]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted)]
    public async Task MainPhaseTest_OnlyRunsOneTowerPhaseWithoutStartingProduction(ModuleState phase, ModuleState completed)
    {
        await using var modules = new ModuleCollection();
        var main = (MainModule)modules[ModuleNames.MainModule];
        main.Initialize(modules);
        main.RequestPhaseTest(phase);
        await Until(() => main.State == completed);
        Assert.Equal(1, main.StateCompletionCount);
        Assert.Equal(completed, modules[ModuleNames.MainTowerModule].State);
        Assert.Equal(completed, modules[ModuleNames.FlipperModule].State);
        Assert.Equal(0, modules[ModuleNames.MTMeasureHigh].StateCompletionCount);
        Assert.Equal(0, modules[ModuleNames.FTMeasureHigh].StateCompletionCount);
        Assert.Equal(0, modules[ModuleNames.WaferLoadUnLoad].StateCompletionCount);
        Assert.True(main.CanTestPhase);
    }

    [Fact]
    public async Task MainHomeTest_CanStopWhileWaitingAndTestAgain()
    {
        await using var modules = new ModuleCollection();
        var main = (MainModule)modules[ModuleNames.MainModule];
        main.Initialize(modules);
        main.RequestPhaseTest(ModuleState.Homing);
        await Until(() => main.State == ModuleState.Homing && modules[ModuleNames.MainTowerModule].HomeCompletionCount > 0);
        main.CancelPhaseTest();
        await Until(() => main.IsIdle && main.Modules.Values.All(module => module.IsIdle), 2);
        Assert.Equal(0, main.HomeCompletionCount);
        main.RequestPhaseTest(ModuleState.Homing);
        await Until(() => main.State == ModuleState.HomingCompleted, 8);
        Assert.Equal(1, main.HomeCompletionCount);
    }

    [Fact]
    public async Task FailedParentTest_StopsChildTreeAndKeepsOriginalError()
    {
        await using var modules = new ModuleCollection(Array.Empty<ModuleBase>());
        var parent = new ParentModule();
        var child = parent.Add<ControlledModule>(modules);
        child.Failure = new InvalidOperationException("测试设备故障");
        try
        {
            parent.Initialize();
            parent.RequestPhaseTest(ModuleState.Rotating);
            await Until(() => !parent.IsRunning);
            await Until(() => parent.IsIdle && child.IsIdle);
            Assert.Contains("测试设备故障", parent.LastException!.GetBaseException().Message);
        }
        finally
        {
            Assert.NotNull(await Record.ExceptionAsync(async () => await parent.DisposeAsync()));
        }
        // 公共集合共享同一实例，上一轮释放已回收资源，重复释放不会重复执行动作。
    }

    [Fact]
    public async Task CancelBeforeChildDispatch_DoesNotQueueAnotherPhaseAfterStop()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var parent = new DispatchGateParent();
        using var entered = parent.Entered;
        using var release = parent.Release;
        await using var parentLifetime = parent;
        var child = parent.Add<ControlledModule>(common);
        try
        {
            parent.Initialize();
            parent.RequestPhaseTest(ModuleState.Rotating);
            await Until(() => parent.Entered.IsSet);
            parent.CancelPhaseTest();
            parent.Release.Set();
            await Until(() => parent.IsIdle && parent.CanTestPhase, 1);
            Assert.True(child.IsIdle);
            Assert.Equal(0, child.Calls);
        }
        finally
        {
            parent.Release.Set();
        }
    }

    [Fact]
    public async Task CancelMainHomeBeforeDispatch_DoesNotHomeChildrenAfterStop()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var main = new DispatchGateMain();
        using var entered = main.Entered;
        using var release = main.Release;
        await using var mainLifetime = main;
        try
        {
            main.Initialize(common);
            main.RequestPhaseTest(ModuleState.Homing);
            await Until(() => main.Entered.IsSet);
            main.CancelPhaseTest();
            main.Release.Set();
            await Until(() => main.IsIdle && main.CanTestPhase, 1);
            Assert.All(common.Values, module => Assert.Equal(0, module.HomeCompletionCount));
        }
        finally
        {
            main.Release.Set();
        }
    }

    [Fact]
    public async Task CancelParent_PropagatesStopToChildBeforeGrandchildDispatch()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var parent = new ParentModule();
        var child = parent.Add<DispatchGateChild>(common);
        using var entered = child.Entered;
        using var release = child.Release;
        await using var parentLifetime = parent;
        var leaf = child.Add<ControlledModule>(common);
        try
        {
            parent.Initialize();
            parent.RequestPhaseTest(ModuleState.Rotating);
            await Until(() => child.Entered.IsSet);
            parent.CancelPhaseTest();
            child.Release.Set();
            await Until(() => parent.IsIdle && parent.CanTestPhase, 1);
            Assert.True(child.IsIdle);
            Assert.True(leaf.IsIdle);
            Assert.Equal(0, leaf.Calls);
        }
        finally
        {
            child.Release.Set();
        }
    }

    [Fact]
    public void MenuUpgrade_PreservesCustomEntriesAndDoesNotRestoreExplicitlyEmptyGroup()
    {
        var path = Path.Combine(Path.GetTempPath(), "module-menu-" + Guid.NewGuid().ToString("N"), "AppMenuConfig.json");
        var service = new AppMenuConfigService(path, AppMenuDefaults.CreateMain);
        var config = service.Load();
        var motion = config.Menus.Single(menu => menu.Name == "MotionControl");
        motion.Children.RemoveAll(menu => menu.Name == "ModuleTest");
        motion.Title = "我的运动控制";
        motion.Children[0].IsVisible = false;
        service.Save(config);
        var upgraded = service.Load().Menus.Single(menu => menu.Name == "MotionControl");
        Assert.Equal("我的运动控制", upgraded.Title);
        Assert.False(upgraded.Children[0].IsVisible);
        Assert.Single(upgraded.Children, menu => menu.Name == "ModuleTest");
        Assert.Single(service.Load().Menus.Single(menu => menu.Name == "MotionControl").Children, menu => menu.Name == "ModuleTest");
        config = service.Load();
        config.Menus.Single(menu => menu.Name == "MotionControl").Children.Clear();
        service.Save(config);
        Assert.Empty(service.Load().Menus.Single(menu => menu.Name == "MotionControl").Children);
    }

    internal static async Task Until(Func<bool> condition, int seconds = 4)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    public class ControlledModule : ModuleBase
    {
        public volatile bool Allow;
        public int Calls;
        public ModuleState LastPhase;
        public ManualResetEventSlim? Release;
        public Exception? Failure;
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            if (state == ModuleState.Idle) return false;
            LastPhase = state;
            Interlocked.Increment(ref Calls);
            Release?.Wait(cancellationToken);
            if (Failure is not null) throw Failure;
            return Allow;
        }
    }

    public class ParentModule : ModuleBase
    {
        public T Add<T>(ModuleCollection modules) where T : ModuleBase, new() => RegisterModule<T>(modules, typeof(T).Name);
        protected override bool ExecuteRotation(CancellationToken cancellationToken) =>
            ExecuteChildrenPhase(ModuleState.Rotating, ModuleState.RotationCompleted, cancellationToken, Name);
        protected override bool ExecuteIdle(CancellationToken cancellationToken)
        {
            ClearChildrenPhase();
            return false;
        }
    }

    public sealed class DispatchGateParent : ParentModule
    {
        public ManualResetEventSlim Entered { get; } = new();
        public ManualResetEventSlim Release { get; } = new();
        protected override bool ExecutePhaseTest(ModuleState state, CancellationToken cancellationToken)
        {
            Entered.Set();
            Release.Wait(cancellationToken);
            return base.ExecutePhaseTest(state, cancellationToken);
        }
    }

    public sealed class DispatchGateMain : MainModule
    {
        public ManualResetEventSlim Entered { get; } = new();
        public ManualResetEventSlim Release { get; } = new();
        protected override bool ExecutePhaseTest(ModuleState state, CancellationToken cancellationToken)
        {
            Entered.Set();
            Release.Wait(cancellationToken);
            return base.ExecutePhaseTest(state, cancellationToken);
        }
    }

    public sealed class DispatchGateChild : ParentModule
    {
        public ManualResetEventSlim Entered { get; } = new();
        public ManualResetEventSlim Release { get; } = new();
        protected override bool ExecuteRotation(CancellationToken cancellationToken)
        {
            Entered.Set();
            Release.Wait(cancellationToken);
            return base.ExecuteRotation(cancellationToken);
        }
    }
}
