using System.IO;
using System.Text.Json;

namespace Tests;

public sealed class IoConfigTests
{
    [Theory]
    [InlineData("OutputConfig.json", "Q0000.00", "DO_StartButtonLight", "START按钮灯", "1-DO0", 128)]
    [InlineData("InputConfig.json", "I0000.00", "DI_StartButton", "START按钮", "1-DI0", 160)]
    public void DefaultFiles_ContainRequestedFieldsAndSample(string file, string id, string name, string description, string tube, int count)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "Main", "Config")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var path = Path.Combine(directory.FullName, "Main", "Config", "Machine", file);
        Assert.True(File.Exists(path));
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(count, document.RootElement.GetArrayLength());
        var point = document.RootElement[0];
        Assert.Equal(8, point.EnumerateObject().Count());
        Assert.All(document.RootElement.EnumerateArray(), item => Assert.Equal("YK_Ethercat", item.GetProperty("ControllerId").GetString()));
        Assert.Equal(id, point.GetProperty("ID").GetString());
        Assert.Equal(name, point.GetProperty("Name").GetString());
        Assert.Equal(description, point.GetProperty("Description").GetString());
        Assert.Equal("Main", point.GetProperty("Group").GetString());
        Assert.Equal(tube, point.GetProperty("Tube").GetString());
        Assert.False(point.GetProperty("Reverse").GetBoolean());
        Assert.True(point.GetProperty("IsEnable").GetBoolean());
    }
    [Fact]
    public void LoadAndSave_PreserveAllFieldsAndExistingFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "io-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new BasicConfig.Services.IoConfigService(directory);
            Assert.Equal("InputConfig.json", Path.GetFileName(service.InputConfigPath));
            Assert.Equal("OutputConfig.json", Path.GetFileName(service.OutputConfigPath));
            var outputs = service.LoadOutputs();
            var inputs = service.LoadInputs();
            Assert.Equal("I0000.00", Assert.Single(outputs).Id);
            Assert.Equal("Q0000.00", Assert.Single(inputs).Id);
            var originalInput = File.ReadAllText(service.InputConfigPath);
            outputs[0] = new BasicConfig.Models.IoPointConfiguration
            {
                Id = "CUSTOM.07", Name = "CustomPoint", Description = "自定义说明", Group = "Auxiliary", Tube = "2-07", Reverse = true, IsEnabled = false
            };
            service.SaveOutputs(outputs);
            var saved = File.ReadAllText(service.OutputConfigPath);
            var reloaded = Assert.Single(new BasicConfig.Services.IoConfigService(directory).LoadOutputs());
            Assert.Equal("CUSTOM.07", reloaded.Id);
            Assert.Equal("CustomPoint", reloaded.Name);
            Assert.Equal("自定义说明", reloaded.Description);
            Assert.Equal("Auxiliary", reloaded.Group);
            Assert.Equal("2-07", reloaded.Tube);
            Assert.True(reloaded.Reverse);
            Assert.False(reloaded.IsEnabled);
            Assert.Equal(saved, File.ReadAllText(service.OutputConfigPath));
            Assert.Equal(originalInput, File.ReadAllText(service.InputConfigPath));
            using var json = JsonDocument.Parse(saved);
            var point = json.RootElement[0];
            Assert.Equal("CUSTOM.07", point.GetProperty("ID").GetString());
            Assert.True(point.GetProperty("Reverse").GetBoolean());
            Assert.False(point.GetProperty("IsEnable").GetBoolean());
            service.SaveInputs([]);
            Assert.Empty(service.LoadInputs());
            Assert.Equal(saved, File.ReadAllText(service.OutputConfigPath));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void DamagedFile_IsReportedAndNotReplacedWithDefaults()
    {
        var directory = Path.Combine(Path.GetTempPath(), "io-config-damaged-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var service = new BasicConfig.Services.IoConfigService(directory);
            File.WriteAllText(service.InputConfigPath, "invalid-json");
            Assert.Throws<IOException>(() => service.LoadInputs());
            Assert.Equal("invalid-json", File.ReadAllText(service.InputConfigPath));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
