using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;

namespace Tests;

public sealed class BasicConfigServiceTests
{
    [Fact]
    public void BasicConfigService_CreatesDefaultsAndPersistsParameterChanges()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"basic-config-tests-{Guid.NewGuid():N}");
        var configPath = Path.Combine(directory, "DeviceParameters.json");

        try
        {
            var service = new BasicConfigService(configPath);
            var configuration = service.Load();

            Assert.Equal(BasicConfigService.CurrentSchemaVersion, configuration.SchemaVersion);
            Assert.Equal(6, configuration.Parameters.Count);
            Assert.True(File.Exists(configPath));

            var maxSpeed = configuration.Parameters.Single(parameter => parameter.Key == "MaxSpeed");
            maxSpeed.Value = "1500";
            service.Save(configuration);

            var reloaded = new BasicConfigService(configPath).Load();
            Assert.Equal("1500", reloaded.Parameters.Single(parameter => parameter.Id == maxSpeed.Id).Value);

            service.DeleteParameter(maxSpeed.Id);
            Assert.DoesNotContain(service.Load().Parameters, parameter => parameter.Id == maxSpeed.Id);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void BasicConfigService_ResetRestoresDefaultParameters()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"basic-config-reset-tests-{Guid.NewGuid():N}");
        var configPath = Path.Combine(directory, "DeviceParameters.json");

        try
        {
            var service = new BasicConfigService(configPath);
            var emptyConfiguration = service.Load();
            emptyConfiguration.Parameters.Clear();
            service.Save(emptyConfiguration);
            service.ResetToDefaults();

            Assert.Equal(6, service.Load().Parameters.Count);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}