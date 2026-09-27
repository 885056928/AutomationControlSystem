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
            Assert.True(File.Exists(configPath));

            service.SetLanguage("en-US");
            service.SetTheme(true);
            service.SetVersion("1.2.0");
            service.SetDeviceCode("DEVICE-002");

            var reloaded = new AppConfigService(configPath);

            Assert.Equal("en-US", reloaded.Current.Language);
            Assert.Equal("Light", reloaded.Current.Theme);
            Assert.Equal("1.2.0", reloaded.Current.Version);
            Assert.Equal("DEVICE-002", reloaded.Current.DeviceCode);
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
