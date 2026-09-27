namespace Common.Models;

public sealed class AppConfig
{
    public string Language { get; set; } = "zh-CN";

    public string Theme { get; set; } = "Dark";

    public string Version { get; set; } = "1.0.0";

    public string DeviceCode { get; set; } = "DEVICE-001";

    public string LogDirectory { get; set; } = "Logs";

    public int LogRetentionDays { get; set; } = 30;

    public int LogMaxSizeMb { get; set; } = 1024;
}
