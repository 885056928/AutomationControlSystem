using System.IO;
using System.Text.Json;
using BasicConfig.Models;
using BasicConfig.Services;

namespace Tests;

public sealed class AxisConfigTests
{
    [Fact]
    public void MissingFile_CreatesExampleAndRoundTripPreservesFiveFields()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            var service = new AxisConfigService(directory);
            Assert.Equal(Path.Combine(directory, "AxisConfig.json"), service.ConfigPath);
            var axis = Assert.Single(service.Load());
            Assert.Equal(0, axis.AxisNo);
            Assert.Equal("X", axis.AxisName);
            Assert.Equal("X方向移动轴", axis.Description);
            Assert.Equal("Main", axis.Group);
            Assert.Equal("EtelAxis", axis.Type);
            service.Save([new AxisConfiguration { AxisNo = 7, AxisName = "Y", Description = "Y方向移动轴", Group = "Auxiliary", Type = "OtherAxis" }]);
            var saved = File.ReadAllText(service.ConfigPath);
            var reloaded = Assert.Single(new AxisConfigService(directory).Load());
            Assert.Equal(7, reloaded.AxisNo);
            Assert.Equal("Y", reloaded.AxisName);
            Assert.Equal("Y方向移动轴", reloaded.Description);
            Assert.Equal("Auxiliary", reloaded.Group);
            Assert.Equal("OtherAxis", reloaded.Type);
            using var document = JsonDocument.Parse(saved);
            var point = document.RootElement[0];
            Assert.Equal(5, point.EnumerateObject().Count());
            Assert.Equal(7, point.GetProperty("AxisNo").GetInt32());
            Assert.Equal("Y", point.GetProperty("AxisName").GetString());
            Assert.Equal("Y方向移动轴", point.GetProperty("Description").GetString());
            Assert.Equal("Auxiliary", point.GetProperty("Group").GetString());
            Assert.Equal("OtherAxis", point.GetProperty("Type").GetString());
            Assert.Equal(saved, File.ReadAllText(service.ConfigPath));
            service.Save([]);
            Assert.Empty(service.Load());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void DamagedFile_IsReportedAndPreserved()
    {
        var directory = Path.Combine(Path.GetTempPath(), "axis-config-damaged-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            var service = new AxisConfigService(directory);
            File.WriteAllText(service.ConfigPath, "invalid-json");
            Assert.Throws<IOException>(() => service.Load());
            Assert.Equal("invalid-json", File.ReadAllText(service.ConfigPath));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
