using System.Reflection;
using Motion.MainModules;
using Motion.Models;
using Motion.Services;

namespace Tests;

/// <summary>验证模块名称查找、集合实例隔离及已启动模块的资源归属。</summary>
public sealed class ModuleCollectionTests
{
    [Fact]
    public async Task DefaultCollection_RegistersAllNamedModulesWithoutStartingThreads()
    {
        await using var modules = new ModuleCollection();
        var names = typeof(ModuleNames).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!).ToArray();

        Assert.Equal(25, modules.Count);
        Assert.Equal(modules.Count, names.Length);
        Assert.Equal(names.Order(), modules.Keys.Order());
        foreach (var name in names)
        {
            Assert.True(modules.TryGetValue(name, out var module));
            Assert.NotNull(module);
            Assert.Same(module, modules[name]);
            Assert.Equal(name, module.Name);
            Assert.Equal(name, module.GetType().Name);
            Assert.False(module.IsRunning);
        }
        Assert.IsType<MainModule>(modules["MainModule"]);
    }

    [Fact]
    public async Task Lookup_IsCaseSensitiveAndDoesNotCreateUnknownModules()
    {
        await using var modules = new ModuleCollection();
        Assert.False(modules.TryGetValue("mainmodule", out var missing));
        Assert.Null(missing);
        Assert.Throws<KeyNotFoundException>(() => modules["UnknownModule"]);
        Assert.Throws<ArgumentNullException>(() => modules[null!]);
        Assert.Equal(25, modules.Count);
    }

    [Fact]
    public async Task Collections_HaveIndependentModuleInstances()
    {
        await using var first = new ModuleCollection();
        await using var second = new ModuleCollection();
        first[ModuleNames.MainModule].ChangeState(ModuleState.Homing);

        Assert.NotSame(first[ModuleNames.MainModule], second[ModuleNames.MainModule]);
        Assert.Equal(ModuleState.Idle, second[ModuleNames.MainModule].State);
    }

    [Fact]
    public async Task Dispose_StopsAllOwnedThreadsAndPreventsRestart()
    {
        var modules = new ModuleCollection();
        try
        {
            foreach (var module in modules.Values) module.Initialize();
            Assert.All(modules.Values, module => Assert.True(module.IsRunning));
        }
        finally
        {
            await modules.DisposeAsync();
        }

        Assert.All(modules.Values, module =>
        {
            Assert.False(module.IsRunning);
            Assert.Throws<ObjectDisposedException>(module.Initialize);
        });
        await modules.DisposeAsync();
    }
}
