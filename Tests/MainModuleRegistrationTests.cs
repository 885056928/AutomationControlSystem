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

        var expected = typeof(MainModule).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(MainModule).Namespace && type != typeof(MainModule)
                && !type.IsAbstract && typeof(ModuleBase).IsAssignableFrom(type))
            .Select(type => type.Name).Order().ToArray();
        Assert.Equal(24, modules.Count);
        var childNames = new[]
        {
            ModuleNames.PickChipModule, ModuleNames.IDBModule, ModuleNames.FlipperToMainModule,
            ModuleNames.MainToFlipperModule, ModuleNames.AlignerChipModule, ModuleNames.SD5SModule,
            ModuleNames.BraidModule, ModuleNames.ClearModule,
            ModuleNames.DropChipModule, ModuleNames.PDBModule, ModuleNames.SealingFilm,
            ModuleNames.SDBModule, ModuleNames.CutBraidModule, ModuleNames.LoadBraid, ModuleNames.UnLoadBraid
        };
        Assert.Equal(expected.Concat(childNames).Order(), modules.Keys.Order());
        Assert.False(modules.ContainsKey(ModuleNames.MainModule));
        Assert.All(modules.Values, module => Assert.True(module.IsRunning));
        Assert.Equal(9, main.Modules.Count);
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
        Assert.Equal(24, modules.Count);
    }

    [Fact]
    public async Task Initialize_DefaultCollectionPreservesAllRegisteredInstances()
    {
        await using var modules = new ModuleCollection();
        var previous = modules.ToDictionary(pair => pair.Key, pair => pair.Value);
        var main = Assert.IsType<MainModule>(modules[ModuleNames.MainModule]);
        main.Initialize(modules);

        Assert.Equal(25, modules.Count);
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
