using System.IO;
using Common.Services;

namespace Tests;

public sealed class AppConfigServiceTests
{
    [Fact]
    public void ConfigService_CreatesAndPersistsSettings()
    {
        var configPath = Path.Combine(Path.GetTempPath(), $"automation-config-{Guid.NewGuid():N}", "SystemConfig");

        try
        {
            var service = new AppConfigService(configPath);

            Assert.Equal("zh-CN", service.Current.Language);
            Assert.Equal("Dark", service.Current.Theme);
            Assert.Equal("1.0.0", service.Current.Version);
            Assert.Equal("DEVICE-001", service.Current.DeviceCode);
            Assert.Equal("Logs", service.Current.LogDirectory);
            Assert.Equal(30, service.Current.LogRetentionDays);
            Assert.Equal(1024, service.Current.LogMaxSizeMb);
            Assert.True(File.Exists(configPath));

            service.SetLanguage("en-US");
            service.SetTheme(true);
            service.SetVersion("1.2.0");
            service.SetDeviceCode("DEVICE-002");
            service.SetLogSettings("D:\\AutomationLogs", 15, 512);

            var reloaded = new AppConfigService(configPath);

            Assert.Equal("en-US", reloaded.Current.Language);
            Assert.Equal("Light", reloaded.Current.Theme);
            Assert.Equal("1.2.0", reloaded.Current.Version);
            Assert.Equal("DEVICE-002", reloaded.Current.DeviceCode);
            Assert.Equal("D:\\AutomationLogs", reloaded.Current.LogDirectory);
            Assert.Equal(15, reloaded.Current.LogRetentionDays);
            Assert.Equal(512, reloaded.Current.LogMaxSizeMb);
        }
        finally
        {
            if (File.Exists(configPath))
            {
                File.Delete(configPath);
            }

            var directory = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
