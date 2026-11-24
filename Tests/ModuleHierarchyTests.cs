using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

/// <summary>验证私有集合隔离、公共实例共享、递归初始化及释放边界。</summary>
public sealed class ModuleHierarchyTests
{
    [Fact]
    public async Task EveryModule_HasAnIndependentChildCollection()
    {
        await using var common = new ModuleCollection();
        var collections = common.Values.Select(module => module.Modules).ToArray();
        Assert.Equal(common.Count, collections.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.All(common.Values, module => Assert.False(module.IsRunning));
    }

    [Fact]
    public async Task MainDispose_StopsItsSharedChildrenAndCommonDisposeCanRepeatSafely()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var main = new MainModule();
        try
        {
            main.Initialize(common);
            Assert.All(main.Modules.Values, module => Assert.True(module.IsRunning));
            Assert.Equal(4, main.Modules[ModuleNames.FlipperModule].Modules.Count);
            Assert.Equal(15, main.Modules[ModuleNames.MainTowerModule].Modules.Count);
            Assert.Equal(7, main.Modules[ModuleNames.MainTowerModule].Modules[ModuleNames.TableReelModule1].Modules.Count);
            Assert.All(main.Modules.Values.Where(module => module is DebugModule or MonitorModule), module => Assert.Empty(module.Modules));
        }
        finally
        {
            await main.DisposeAsync();
        }
        Assert.All(common.Values, module => Assert.False(module.IsRunning));
        await common.DisposeAsync();
    }

    [Fact]
    public async Task Initialize_RecursesIntoChildCollectionsUsingTheSameCommonInstances()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var parent = new ParentModule();
        var child = parent.Register<ParentModule>(common, nameof(ParentModule));
        var grandchild = child.Register<FTMeasureHigh>(common, ModuleNames.FTMeasureHigh);
        parent.Initialize();

        Assert.True(parent.IsRunning);
        Assert.True(child.IsRunning);
        Assert.True(grandchild.IsRunning);
        Assert.Single(parent.Modules);
        Assert.Single(child.Modules);
        Assert.Same(child, common[nameof(ParentModule)]);
        Assert.Same(grandchild, common[ModuleNames.FTMeasureHigh]);
    }

    [Fact]
    public async Task LoopFailure_StillDisposesChildrenAndPreservesOriginalException()
    {
        var error = new InvalidOperationException("parent loop failed");
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var parent = new ParentModule { CycleError = error, Failed = failed };
        var child = parent.Register<FTMeasureHigh>(common, ModuleNames.FTMeasureHigh);
        parent.Initialize();
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(3));

        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(async () => await parent.DisposeAsync()));
        Assert.False(parent.IsRunning);
        Assert.False(child.IsRunning);
        await parent.DisposeAsync();
    }

    [Fact]
    public async Task Registration_RejectsUsingTheLocalCollectionAsTheCommonCollection()
    {
        await using var main = new MainModule();
        Assert.Throws<ArgumentException>(() => main.Initialize(main.Modules));
        Assert.False(main.IsRunning);
        Assert.Empty(main.Modules);
    }

    [Fact]
    public async Task FailedChildInitialization_PreventsParentStartAndDisposeReclaimsEarlierChildren()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var parent = new ParentModule();
        var first = parent.Register<FTMeasureHigh>(common, ModuleNames.FTMeasureHigh);
        parent.Register<FailingInitModule>(common, nameof(FailingInitModule));
        try
        {
            Assert.Throws<InvalidOperationException>(parent.Initialize);
            Assert.False(parent.IsRunning);
            Assert.True(first.IsRunning);
        }
        finally
        {
            await parent.DisposeAsync();
        }
        Assert.False(first.IsRunning);
    }

    [Fact]
    public async Task ExitTimeout_KeepsChildrenAliveUntilParentActuallyStops()
    {
        using var release = new ManualResetEventSlim(false);
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var parent = new ParentModule { Block = release, Entered = entered };
        var child = parent.Register<FTMeasureHigh>(common, ModuleNames.FTMeasureHigh);
        try
        {
            parent.Initialize();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await Assert.ThrowsAsync<TimeoutException>(async () => await parent.DisposeAsync());
            Assert.True(parent.IsRunning);
            Assert.True(child.IsRunning);
        }
        finally
        {
            release.Set();
            await parent.DisposeAsync();
        }
        Assert.False(child.IsRunning);
    }

    [Fact]
    public async Task ParentAndChildLoopFailures_AreBothPreservedDuringDisposal()
    {
        await using var common = new ModuleCollection(Array.Empty<ModuleBase>());
        var parentError = new InvalidOperationException("parent failed");
        var childError = new InvalidOperationException("child failed");
        var parent = new ParentModule
        {
            CycleError = parentError,
            Failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var child = parent.Register<ParentModule>(common, nameof(ParentModule));
        child.CycleError = childError;
        child.Failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        parent.Initialize();
        await Task.WhenAll(parent.Failed.Task, child.Failed.Task).WaitAsync(TimeSpan.FromSeconds(3));

        var errors = await Assert.ThrowsAsync<AggregateException>(async () => await parent.DisposeAsync());
        Assert.Contains(errors.Flatten().InnerExceptions, error => ReferenceEquals(error, parentError));
        Assert.Contains(errors.Flatten().InnerExceptions, error => ReferenceEquals(error.InnerException, childError));
        Assert.False(parent.IsRunning);
        Assert.False(child.IsRunning);
        await parent.DisposeAsync();
    }

    public sealed class FailingInitModule : ModuleBase
    {
        public override void Initialize() => throw new InvalidOperationException("child initialization failed");
    }

    public sealed class ParentModule : ModuleBase
    {
        public Exception? CycleError { get; set; }
        public TaskCompletionSource? Failed { get; set; }
        public ManualResetEventSlim? Block { get; set; }
        public TaskCompletionSource? Entered { get; set; }

        public TModule Register<TModule>(ModuleCollection common, string name) where TModule : ModuleBase, new()
        {
            return RegisterModule<TModule>(common, name);
        }

        protected override void ExecuteCycle(CancellationToken cancellationToken)
        {
            if (Block is not null)
            {
                Entered?.TrySetResult();
                if (!Block.Wait(TimeSpan.FromSeconds(12))) throw new TimeoutException("test release missing");
            }
            if (CycleError is not null)
            {
                Failed?.TrySetResult();
                throw CycleError;
            }
        }
    }
}
