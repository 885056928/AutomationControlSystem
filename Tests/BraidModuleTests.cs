using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;
using Braid = Motion.SubModules.BraidModule;

namespace Tests;

public sealed class BraidModuleTests
{
    [Theory]
    [InlineData(ModuleState.Homing, ModuleState.HomingCompleted)]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted)]
    public async Task Phase_WaitsForAllSevenAndDoesNotReusePreviousCompletion(ModuleState phase, ModuleState completed)
    {
        var fixture = CreateChildren();
        await using var common = new ModuleCollection(fixture.Children);
        await using var tower = new Braid();
        tower.Initialize(common);
        tower.ChangeState(phase);
        await Until(() => fixture.Gates.All(gate => gate.Seen == phase));
        foreach (var gate in fixture.Gates.Take(6)) gate.Allow = true;
        await Until(() => fixture.Children.Take(6).All(child => child.State == completed));
        Assert.Equal(phase, tower.State);
        Assert.Equal(0, tower.StateCompletionCount);
        tower.Initialize(common);
        Assert.All(fixture.Children.Take(6), child => Assert.Equal(1, child.StateCompletionCount));
        fixture.Gates[6].Allow = true;
        await Until(() => tower.State == completed);
        Assert.Equal(1, tower.StateCompletionCount);
        fixture.Gates[6].Allow = false;
        tower.ChangeState(phase);
        await Until(() => fixture.Children.Take(6).All(child => child.StateCompletionCount == 2));
        Assert.Equal(phase, tower.State);
        Assert.Equal(1, tower.StateCompletionCount);
        fixture.Gates[6].Allow = true;
        await Until(() => tower.StateCompletionCount == 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LastChildFaultOrStop_IsDetectedWhileEarlierChildrenAreWaiting(bool fault)
    {
        var fixture = CreateChildren();
        await using var common = new ModuleCollection(fixture.Children);
        var tower = new Braid();
        tower.Initialize(common);
        tower.ChangeState(ModuleState.AfterRotation);
        await Until(() => fixture.Gates.All(gate => gate.Seen == ModuleState.AfterRotation));
        if (fault) fixture.Gates[6].Fail = true;
        else await fixture.Children[6].ExitAsync();
        try
        {
            await Until(() => !tower.IsRunning);
            Assert.Contains(ModuleNames.UnLoadBraid, tower.LastException!.Message);
            Assert.Equal(0, tower.StateCompletionCount);
            if (fault) Assert.NotNull(tower.LastException.InnerException);
        }
        finally
        {
            await Record.ExceptionAsync(() => tower.DisposeAsync().AsTask());
        }
    }

    [Fact]
    public async Task Pause_PreservesProgressAndExitCanInterruptWaiting()
    {
        var fixture = CreateChildren();
        await using var common = new ModuleCollection(fixture.Children);
        await using var tower = new ObservedTower();
        tower.Initialize(common);
        tower.ChangeState(ModuleState.AfterRotation);
        await Until(() => fixture.Gates.All(gate => gate.Seen == ModuleState.AfterRotation));
        tower.SetRunPaused(true);
        foreach (var gate in fixture.Gates) gate.Allow = true;
        await tower.PausedCycles.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(0, tower.StateCompletionCount);
        tower.SetRunPaused(false);
        await Until(() => tower.State == ModuleState.AfterRotationCompleted);
        Assert.All(fixture.Children, child => Assert.Equal(1, child.StateCompletionCount));
        fixture.Gates[0].Allow = false;
        tower.ChangeState(ModuleState.BeforeRotation);
        await Until(() => fixture.Gates[0].Seen == ModuleState.BeforeRotation);
        await tower.ExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(tower.IsRunning);
        Assert.Equal(1, tower.StateCompletionCount);
    }

    [Fact]
    public async Task StandaloneInitialization_ReusesSevenChildrenAndDisposesAllThreads()
    {
        var tower = new Braid();
        try
        {
            tower.Initialize();
            var children = tower.Modules.Values.ToArray();
            Assert.Equal(7, children.Length);
            tower.Initialize();
            Assert.Equal(children, tower.Modules.Values);
            Assert.All(children, child => Assert.True(child.IsRunning));
        }
        finally
        {
            await tower.DisposeAsync();
        }
        Assert.All(tower.Modules.Values, child => Assert.False(child.IsRunning));
    }

    private static async Task Until(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!predicate()) await Task.Delay(10, timeout.Token);
    }

    private sealed class ObservedTower : Braid
    {
        private int _pausedCycles;
        public TaskCompletionSource PausedCycles { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override void ExecuteCycle(CancellationToken cancellationToken)
        {
            if (IsRunPaused && Interlocked.Increment(ref _pausedCycles) >= 3) PausedCycles.TrySetResult();
        }
    }

    private static (ModuleBase[] Children, FlipperModuleTests.PhaseGate[] Gates) CreateChildren()
    {
        var item0 = new DropChipModule();
        var item1 = new PDBModule();
        var item2 = new SealingFilm();
        var item3 = new SDBModule();
        var item4 = new CutBraidModule();
        var item5 = new LoadBraid();
        var item6 = new UnLoadBraid();
        return (new ModuleBase[] { item0, item1, item2, item3, item4, item5, item6 },
            new[] { item0.Gate, item1.Gate, item2.Gate, item3.Gate, item4.Gate, item5.Gate, item6.Gate });
    }

    public sealed class DropChipModule : Motion.SubModules.DropChipModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class PDBModule : Motion.SubModules.PDBModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class SealingFilm : Motion.SubModules.SealingFilm
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class SDBModule : Motion.SubModules.SDBModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class CutBraidModule : Motion.SubModules.CutBraidModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class LoadBraid : Motion.SubModules.LoadBraid
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class UnLoadBraid : Motion.SubModules.UnLoadBraid
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    [Fact]
    public async Task MainInitialization_RegistersSevenSharedChildrenUnderBraid()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new MainModule();
        main.Initialize(common);
        var tower = main.Modules[ModuleNames.MainTowerModule];
        var first = Assert.IsType<Braid>(tower.Modules[ModuleNames.TableReelModule1]);
        var second = Assert.IsType<Braid>(tower.Modules[ModuleNames.TableReelModule2]);
        var stations = new[] { "DropModule", "PocketBackVision", "SealingFilmModule", "SealingVision", "CutModule", "LoadBraidModule", "UnLoadBraidModule" };
        Assert.Equal(stations.Length, first.Modules.Count);
        Assert.Equal(stations.Length, second.Modules.Count);
        foreach (var station in stations)
        {
            var left = first.Modules[$"{first.Name}.{station}"];
            var right = second.Modules[$"{second.Name}.{station}"];
            Assert.NotSame(left, right);
            Assert.Same(common[left.Name], left);
            Assert.Same(common[right.Name], right);
            Assert.True(left.IsRunning);
            Assert.True(right.IsRunning);
        }

        first.ChangeState(ModuleState.BeforeRotation);
        await Until(() => first.State == ModuleState.BeforeRotationCompleted);
        Assert.All(first.Modules.Values, child => Assert.Equal(1, child.StateCompletionCount));
        Assert.All(second.Modules.Values, child => Assert.Equal(0, child.StateCompletionCount));
    }
}
