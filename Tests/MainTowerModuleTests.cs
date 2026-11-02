using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

public sealed class MainTowerModuleTests
{
    [Theory]
    [InlineData(ModuleState.Homing, ModuleState.HomingCompleted)]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted)]
    public async Task Phase_WaitsForAllFiveAndDoesNotReusePreviousCompletion(ModuleState phase, ModuleState completed)
    {
        var fixture = CreateChildren();
        await using var common = new ModuleCollection(fixture.Children);
        await using var tower = new MainTowerModule();
        tower.Initialize(common);
        tower.ChangeState(phase);
        await Until(() => fixture.Gates.All(gate => gate.Seen == phase));
        foreach (var gate in fixture.Gates.Take(4)) gate.Allow = true;
        await Until(() => fixture.Children.Take(4).All(child => child.State == completed));
        Assert.Equal(phase, tower.State);
        Assert.Equal(0, tower.StateCompletionCount);
        tower.Initialize(common);
        Assert.All(fixture.Children.Take(4), child => Assert.Equal(1, child.StateCompletionCount));
        fixture.Gates[4].Allow = true;
        await Until(() => tower.State == completed);
        Assert.Equal(1, tower.StateCompletionCount);
        fixture.Gates[4].Allow = false;
        tower.ChangeState(phase);
        await Until(() => fixture.Children.Take(4).All(child => child.StateCompletionCount == 2));
        Assert.Equal(phase, tower.State);
        Assert.Equal(1, tower.StateCompletionCount);
        fixture.Gates[4].Allow = true;
        await Until(() => tower.StateCompletionCount == 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LastChildFaultOrStop_IsDetectedWhileEarlierChildrenAreWaiting(bool fault)
    {
        var fixture = CreateChildren();
        await using var common = new ModuleCollection(fixture.Children);
        var tower = new MainTowerModule();
        tower.Initialize(common);
        tower.ChangeState(ModuleState.AfterRotation);
        await Until(() => fixture.Gates.All(gate => gate.Seen == ModuleState.AfterRotation));
        if (fault) fixture.Gates[4].Fail = true;
        else await fixture.Children[4].ExitAsync();
        try
        {
            await Until(() => !tower.IsRunning);
            Assert.Contains(ModuleNames.ClearModule, tower.LastException!.Message);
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
    public async Task StandaloneInitialization_ReusesFiveChildrenAndDisposesAllThreads()
    {
        var tower = new MainTowerModule();
        try
        {
            tower.Initialize();
            var children = tower.Modules.Values.ToArray();
            Assert.Equal(5, children.Length);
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

    private sealed class ObservedTower : MainTowerModule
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
        var handoff = new MainToFlipperModule();
        var aligner = new AlignerChipModule();
        var sd5s = new SD5SModule();
        var braid = new BraidModule();
        var clear = new ClearModule();
        return (new ModuleBase[] { handoff, aligner, sd5s, braid, clear },
            new[] { handoff.Gate, aligner.Gate, sd5s.Gate, braid.Gate, clear.Gate });
    }

    public sealed class MainToFlipperModule : Motion.SubModules.MainToFlipperModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class AlignerChipModule : Motion.SubModules.AlignerChipModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class SD5SModule : Motion.SubModules.SD5SModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class BraidModule : Motion.SubModules.BraidModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class ClearModule : Motion.SubModules.ClearModule
    {
        public FlipperModuleTests.PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    [Fact]
    public async Task MainInitialization_RegistersFiveSharedChildrenAndStartsThem()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new MainModule();
        main.Initialize(common);
        var tower = Assert.IsType<MainTowerModule>(main.Modules[ModuleNames.MainTowerModule]);
        Assert.Equal(5, tower.Modules.Count);
        foreach (var name in new[] { ModuleNames.MainToFlipperModule, ModuleNames.AlignerChipModule, ModuleNames.SD5SModule, ModuleNames.BraidModule, ModuleNames.ClearModule })
        {
            Assert.Same(common[name], tower.Modules[name]);
            Assert.True(tower.Modules[name].IsRunning);
        }
        Assert.Equal(9, main.Modules.Count);
    }
}
