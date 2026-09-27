namespace BasicConfig.Models;

public sealed class DeviceConfiguration
{
    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset ModifiedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<DeviceParameter> Parameters { get; set; } = [];
}