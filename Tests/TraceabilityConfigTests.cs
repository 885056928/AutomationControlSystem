using System.IO;
using BasicConfig.Services;
using Common.Persistence;
using RunTimeData.Services;

namespace Tests;

public sealed class TraceabilityConfigTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"traceability-config-{Guid.NewGuid():N}");

    [Fact]
    public void LoadLegacyConfiguration_AddsMissingNumbersAndPreservesExistingValues()
    {
        var path = Path.Combine(_directory, "SystemConfig.json");
        var configuration = BasicConfigService.CreateDefault();
        configuration.Parameters.RemoveAll(p => p.Key is "BatchNumber" or "WaferNumber" or "TapeNumber");
        configuration.Parameters.Add(new() { Key = "BatchNumber", Value = "BATCH-EXISTING" });
        configuration.Parameters.Single(p => p.Key == "DeviceCode").Value = "CUSTOM-DEVICE";
        new JsonFileStore<BasicConfig.Models.DeviceConfiguration>(path).Save(configuration);
        var runtime = new RuntimeParameterStore();
        var loaded = new BasicConfigService(path, runtime).Load();
        Assert.Equal("BATCH-EXISTING", loaded.Parameters.Single(p => p.Key == "BatchNumber").Value);
        Assert.Equal("CUSTOM-DEVICE", loaded.Parameters.Single(p => p.Key == "DeviceCode").Value);
        foreach (var key in new[] { "WaferNumber", "TapeNumber" })
            Assert.Equal(string.Empty, loaded.Parameters.Single(p => p.Key == key).Value);
        Assert.Equal(9, loaded.Parameters.Count);
        Assert.Equal(9, new JsonFileStore<BasicConfig.Models.DeviceConfiguration>(path).Load().Parameters.Count);
        Assert.Equal(9, runtime.Device!.Parameters.Length);
        var saved = File.ReadAllText(path);
        new BasicConfigService(path, runtime).Load();
        Assert.Equal(saved, File.ReadAllText(path));
    }

    [Fact]
    public void SaveNumbers_PersistsToDiskAndRuntime()
    {
        var path = Path.Combine(_directory, "SystemConfig.json");
        var runtime = new RuntimeParameterStore();
        var service = new BasicConfigService(path, runtime);
        var configuration = service.Load();
        foreach (var key in new[] { "BatchNumber", "WaferNumber", "TapeNumber" })
            configuration.Parameters.Single(p => p.Key == key).Value = key + "-001";
        service.Save(configuration);
        var reloaded = new BasicConfigService(path, runtime).Load();
        foreach (var key in new[] { "BatchNumber", "WaferNumber", "TapeNumber" })
        {
            Assert.Equal(key + "-001", reloaded.Parameters.Single(p => p.Key == key).Value);
            Assert.Equal(key + "-001", runtime.Device!.Parameters.Single(p => p.Key == key).Value);
        }
    }

    [Fact]
    public void MainDisplay_RefreshesFromSavedConfiguration()
    {
        var service = new BasicConfigService(Path.Combine(_directory, "SystemConfig.json"), new RuntimeParameterStore());
        var configuration = service.Load();
        foreach (var key in new[] { "BatchNumber", "WaferNumber", "TapeNumber" })
            configuration.Parameters.Single(p => p.Key == key).Value = key + "-001";
        service.Save(configuration);
        var users = new FakeUserService();
        users.Authenticate("admin", "123456");
        using var viewModel = new Main.ViewModels.MainViewModel("admin", users);
        viewModel.RefreshTraceabilityNumbers(service);
        Assert.Equal("BatchNumber-001", viewModel.BatchNumber);
        Assert.Equal("WaferNumber-001", viewModel.WaferNumber);
        Assert.Equal("TapeNumber-001", viewModel.TapeNumber);
        configuration.Parameters.Single(p => p.Key == "BatchNumber").Value = "BATCH-UPDATED";
        service.Save(configuration);
        viewModel.RefreshTraceabilityNumbers(service);
        Assert.Equal("BATCH-UPDATED", viewModel.BatchNumber);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
