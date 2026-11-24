using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

public sealed class FlipperModuleTests
{
    [Theory]
    [InlineData(ModuleState.Homing, ModuleState.HomingCompleted)]
    [InlineData(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted)]
    [InlineData(ModuleState.Rotating, ModuleState.RotationCompleted)]
    [InlineData(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted)]
    public async Task Phase_WaitsForAllThreeChildrenAndRequiresNewCompletions(ModuleState phase, ModuleState completed)
    {
        var pick = new PickChipModule();
        var idb = new IDBModule();
        var handoff = new FlipperToMainModule();
        await using var common = new ModuleCollection(new ModuleBase[] { pick, idb, handoff });
        await using var flipper = new FlipperModule();
        flipper.Initialize(common);
        flipper.ChangeState(phase);
        await Until(() => pick.Gate.Seen == phase && idb.Gate.Seen == phase && handoff.Gate.Seen == phase);
        pick.Gate.Allow = idb.Gate.Allow = true;
        await Until(() => pick.State == completed && idb.State == completed);
        Assert.Equal(phase, flipper.State);
        Assert.Equal(0, flipper.StateCompletionCount);
        handoff.Gate.Allow = true;
        await Until(() => flipper.State == completed);
        Assert.Equal(1, flipper.StateCompletionCount);
        handoff.Gate.Allow = false;
        flipper.ChangeState(phase);
        await Until(() => pick.StateCompletionCount == 2 && idb.StateCompletionCount == 2);
        Assert.Equal(phase, flipper.State);
        Assert.Equal(1, flipper.StateCompletionCount);
        handoff.Gate.Allow = true;
        await Until(() => flipper.StateCompletionCount == 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LastChildFailure_IsDetectedEvenWhenFirstChildIsStillWaiting(bool fault)
    {
        var pick = new PickChipModule();
        var idb = new IDBModule();
        var handoff = new FlipperToMainModule();
        await using var common = new ModuleCollection(new ModuleBase[] { pick, idb, handoff });
        var flipper = new FlipperModule();
        flipper.Initialize(common);
        flipper.ChangeState(ModuleState.AfterRotation);
        await Until(() => pick.Gate.Seen == ModuleState.AfterRotation && handoff.Gate.Seen == ModuleState.AfterRotation);
        if (fault) handoff.Gate.Fail = true;
        else await handoff.ExitAsync();
        try
        {
            await Until(() => !flipper.IsRunning);
            Assert.Contains(ModuleNames.FlipperToMainModule, flipper.LastException!.Message);
            if (fault) Assert.NotNull(flipper.LastException.InnerException);
            else Assert.Null(flipper.LastException.InnerException);
            Assert.Equal(0, flipper.StateCompletionCount);
        }
        finally
        {
            await Record.ExceptionAsync(() => flipper.DisposeAsync().AsTask());
        }
    }

    [Fact]
    public async Task Pause_PreservesCurrentPhaseAndExitDoesNotWaitForChildCompletion()
    {
        var pick = new PickChipModule();
        var idb = new IDBModule();
        var handoff = new FlipperToMainModule();
        await using var common = new ModuleCollection(new ModuleBase[] { pick, idb, handoff });
        await using var flipper = new ObservedFlipper();
        flipper.Initialize(common);
        flipper.ChangeState(ModuleState.AfterRotation);
        await Until(() => pick.Gate.Seen == ModuleState.AfterRotation && handoff.Gate.Seen == ModuleState.AfterRotation);
        flipper.SetRunPaused(true);
        pick.Gate.Allow = idb.Gate.Allow = handoff.Gate.Allow = true;
        await flipper.PausedCycles.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(0, flipper.StateCompletionCount);
        Assert.Equal(ModuleState.AfterRotation, flipper.State);
        flipper.SetRunPaused(false);
        await Until(() => flipper.State == ModuleState.AfterRotationCompleted);
        Assert.All(flipper.Modules.Values, child => Assert.Equal(1, child.StateCompletionCount));
        pick.Gate.Allow = false;
        flipper.ChangeState(ModuleState.BeforeRotation);
        await Until(() => pick.Gate.Seen == ModuleState.BeforeRotation);
        await flipper.ExitAsync().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(flipper.IsRunning);
        Assert.Equal(1, flipper.StateCompletionCount);
    }

    private sealed class ObservedFlipper : FlipperModule
    {
        private int _pausedCycles;
        public TaskCompletionSource PausedCycles { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override void ExecuteCycle(CancellationToken cancellationToken)
        {
            if (IsRunPaused && Interlocked.Increment(ref _pausedCycles) >= 3) PausedCycles.TrySetResult();
        }
    }

    private static async Task Until(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!predicate()) await Task.Delay(10, timeout.Token);
    }

    public sealed class PhaseGate
    {
        private int _seen = -1;
        public ModuleState? Seen => Volatile.Read(ref _seen) < 0 ? null : (ModuleState)Volatile.Read(ref _seen);
        public volatile bool Allow, Fail;
        public bool Run(ModuleState state, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Volatile.Write(ref _seen, (int)state);
            if (Fail) throw new InvalidOperationException("副塔交接流程失败");
            return Allow;
        }
    }

    public sealed class PickChipModule : Motion.SubModules.PickChipModule
    {
        public PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class IDBModule : Motion.SubModules.IDBModule
    {
        public PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    public sealed class FlipperToMainModule : Motion.SubModules.FlipperToMainModule
    {
        public PhaseGate Gate { get; } = new();
        protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
        {
            return state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation
                ? Gate.Run(state, cancellationToken) : base.ExecuteLoopAction(state, cancellationToken);
        }
    }

    [Fact]
    public async Task MainInitialization_RegistersSharedChildrenAndStartsTheirLoops()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new MainModule();
        main.Initialize(common);
        var flipper = Assert.IsType<FlipperModule>(main.Modules[ModuleNames.FlipperModule]);
        Assert.Equal(4, flipper.Modules.Count);
        foreach (var name in new[] { ModuleNames.PickChipModule, ModuleNames.IDBModule, ModuleNames.FlipperToMainModule, ModuleNames.FlipperCleanModule })
        {
            Assert.Same(common[name], flipper.Modules[name]);
            Assert.True(flipper.Modules[name].IsRunning);
        }
        Assert.Equal(7, main.Modules.Count);
    }

    [Fact]
    public async Task StandaloneInitialization_IsIdempotentAndDisposesChildren()
    {
        var flipper = new FlipperModule();
        try
        {
            flipper.Initialize();
            var children = flipper.Modules.Values.ToArray();
            Assert.Equal(4, children.Length);
            flipper.Initialize();
            Assert.Equal(children, flipper.Modules.Values);
            Assert.All(children, child => Assert.True(child.IsRunning));
        }
        finally
        {
            await flipper.DisposeAsync();
        }
        Assert.All(flipper.Modules.Values, child => Assert.False(child.IsRunning));
    }
}
