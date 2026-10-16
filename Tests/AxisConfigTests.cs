using System.IO;
using System.Text.Json;
using BasicConfig.Models;
using BasicConfig.Services;

namespace Tests;

public sealed class AxisConfigTests
{
    [Fact]
    public void ImportedFile_ContainsThirtyFiveAxesWithOriginalMetadata()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "Main", "Config"))) root = root.Parent;
        Assert.NotNull(root);
        var service = new AxisConfigService(Path.Combine(root.FullName, "Main", "Config", "Machine"));
        Assert.True(File.Exists(service.ConfigPath));
        var axes = service.Load();
        Assert.Equal(Enumerable.Range(0, 35), axes.Select(axis => axis.AxisNo));
        Assert.Equal(35, axes.Select(axis => axis.AxisName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(axes, axis => Assert.Equal("AxisYK_Ethercat", axis.Type));
        Assert.Equal("Elevator_Z", axes[0].AxisName);
        Assert.Equal("Elevator Z轴", axes[0].Description);
        Assert.Equal("WaferLoading", axes[0].Group);
        Assert.Equal("Tape&Reel Pusher", axes[33].Description);
        Assert.Equal("AngleCorrectionPusher", axes[34].AxisName);
        // 保留源 XML 的描述文本，包括前导空格，不擅自整理现场参数。
        Assert.Equal(" Angle Correction Pusher", axes[34].Description);
        using var document = JsonDocument.Parse(File.ReadAllText(service.ConfigPath));
        Assert.All(document.RootElement.EnumerateArray(), axis => { Assert.Equal(6, axis.EnumerateObject().Count()); Assert.Equal("YK_Ethercat", axis.GetProperty("ControllerId").GetString()); });
    }

    [Fact]
    public void MissingFile_CreatesExampleAndRoundTripPreservesSixFields()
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
            Assert.Equal(6, point.EnumerateObject().Count());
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
