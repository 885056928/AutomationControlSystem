using Motion.Abstractions;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

/// <summary>验证主模块初始化时补齐一级模块，并保留调用方集合中的既有实例。</summary>
public sealed class MainModuleRegistrationTests
{
    [Fact]
    public async Task Initialize_RegistersAndStartsOtherMainModulesInBothCollections()
    {
        await using var modules = new ModuleCollection(Array.Empty<ModuleBase>());
        await using var main = new MainModule();
        main.Initialize(modules);

        Assert.Equal(57, modules.Count);
        Assert.Equal(new[]
        {
            ModuleNames.MeasureHighModule, ModuleNames.NozzleCheckModule, ModuleNames.WaferLoadUnLoad,
            ModuleNames.FlipperModule, ModuleNames.MainTowerModule, ModuleNames.DebugModule, ModuleNames.MonitorModule
        }, main.Modules.Keys);
        Assert.Equal(new[] { ModuleNames.FTMeasureHigh, ModuleNames.MTMeasureHigh }, main.Modules[ModuleNames.MeasureHighModule].Modules.Keys);
        Assert.Equal(new[] { ModuleNames.MTNozzleCheck, ModuleNames.FTNozzleCheck }, main.Modules[ModuleNames.NozzleCheckModule].Modules.Keys);
        Assert.Equal(new[] { ModuleNames.WaferStageMove, ModuleNames.WaferMapPathPlanning, ModuleNames.NozzlePick, ModuleNames.EjectorPinPush },
            modules[ModuleNames.PickChipModule].Modules.Keys);
        Assert.Equal(new[] { ModuleNames.MarktableBeforeVision, ModuleNames.LaserModule, ModuleNames.MarktableAfterVision },
            modules[ModuleNames.MarktableModule].Modules.Keys);
        foreach (var parent in modules.Values.Prepend(main))
        {
            Assert.All(parent.Modules, pair => Assert.Same(modules[pair.Key], pair.Value));
        }
        Assert.False(modules.ContainsKey(ModuleNames.MainModule));
        Assert.All(modules.Values, module => Assert.True(module.IsRunning));
        Assert.Equal(7, main.Modules.Count);
        Assert.All(main.Modules, pair => Assert.Same(modules[pair.Key], pair.Value));
        Assert.True(main.IsRunning);

        var previous = modules.ToDictionary(pair => pair.Key, pair => pair.Value);
        main.Initialize(modules);
        Assert.Equal(previous.Count, modules.Count);
        Assert.All(modules, pair => Assert.Same(previous[pair.Key], pair.Value));
    }

    [Fact]
    public async Task Initialize_ReusesExistingModuleWithItsCurrentState()
    {
        var flipper = new FlipperModule();
        flipper.ChangeState(ModuleState.BeforeRotation);
        await using var modules = new ModuleCollection(new ModuleBase[] { flipper });
        await using var main = new MainModule();
        main.Initialize(modules);

        Assert.Same(flipper, modules[ModuleNames.FlipperModule]);
        Assert.True(flipper.State is ModuleState.BeforeRotation or ModuleState.BeforeRotationCompleted);
        Assert.Equal(57, modules.Count);
    }

    [Fact]
    public async Task Initialize_DefaultCollectionPreservesAllRegisteredInstances()
    {
        await using var modules = new ModuleCollection();
        var previous = modules.ToDictionary(pair => pair.Key, pair => pair.Value);
        var main = Assert.IsType<MainModule>(modules[ModuleNames.MainModule]);
        main.Initialize(modules);

        Assert.Equal(58, modules.Count);
        Assert.All(modules, pair => Assert.Same(previous[pair.Key], pair.Value));
    }

    [Fact]
    public async Task Initialize_RejectsNullOrDisposedCollectionWithoutStartingMainThread()
    {
        await using var main = new MainModule();
        Assert.Throws<ArgumentNullException>(() => main.Initialize(null!));
        var modules = new ModuleCollection(Array.Empty<ModuleBase>());
        await modules.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => main.Initialize(modules));
        Assert.False(main.IsRunning);
        Assert.Empty(modules);
    }
}
