using System.IO;
using Common.Configuration;
using Common.Models;
using Common.Persistence;

namespace Tests;

public sealed class ConfigurationPathTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"config-path-{Guid.NewGuid():N}");

    [Fact]
    public void DefaultPaths_UseSeparateConfigDirectories()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Config");
        Assert.Equal(Path.Combine(root, "App", "SystemConfig.json"), AppPaths.AppConfigFile);
        Assert.Equal(Path.Combine(root, "Machine", "SystemConfig.json"), AppPaths.BasicConfigFile);
        Assert.Equal(Path.Combine(root, "Recipe", "RecipeConfig1.json"), AppPaths.RecipeConfigFile);
    }

    [Fact]
    public void LegacyConfiguration_IsMigratedOnceWithoutOverwritingEitherFile()
    {
        var legacy = Path.Combine(_directory, "SystemConfig");
        var current = Path.Combine(_directory, "App", "SystemConfig.json");
        new JsonFileStore<AppConfig>(legacy).Save(new AppConfig { DeviceCode = "LEGACY-DEVICE", Theme = "Light" });
        var original = File.ReadAllText(legacy);
        var store = new JsonFileStore<AppConfig>(current, legacy);
        Assert.Equal("LEGACY-DEVICE", store.Load().DeviceCode);
        Assert.Equal(original, File.ReadAllText(legacy));
        store.Save(new AppConfig { DeviceCode = "NEW-DEVICE" });
        Assert.Equal("NEW-DEVICE", new JsonFileStore<AppConfig>(current, legacy).Load().DeviceCode);
        Assert.Equal(original, File.ReadAllText(legacy));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
