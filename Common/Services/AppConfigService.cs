using System.IO;
using System.Text.Json;
using Common.Models;

namespace Common.Services;

public sealed class AppConfigService
{
    private const string DefaultLanguage = "zh-CN";
    private const string DefaultTheme = "Dark";
    private const string DefaultVersion = "1.0.0";
    private const string DefaultDeviceCode = "DEVICE-001";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public AppConfigService(string? configPath = null)
    {
        ConfigPath = configPath ?? Path.Combine(
            AppContext.BaseDirectory,
            "Config",
            "App",
            "SystemConfig");
        Current = Load();
    }

    public string ConfigPath { get; }

    public AppConfig Current { get; private set; }

    public void SetLanguage(string language)
    {
        Current.Language = language;
        Save();
    }

    public void SetTheme(bool lightTheme)
    {
        Current.Theme = lightTheme ? "Light" : "Dark";
        Save();
    }

    public void SetVersion(string version)
    {
        Current.Version = version;
        Save();
    }

    public void SetDeviceCode(string deviceCode)
    {
        Current.DeviceCode = deviceCode;
        Save();
    }

    public void Save()
    {
        var directory = Path.GetDirectoryName(ConfigPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(Current, JsonOptions));
    }

    private AppConfig Load()
    {
        if (!File.Exists(ConfigPath))
        {
            var defaultConfig = new AppConfig
            {
                Language = DefaultLanguage,
                Theme = DefaultTheme,
                Version = DefaultVersion,
                DeviceCode = DefaultDeviceCode
            };
            Current = defaultConfig;
            Save();
            return defaultConfig;
        }

        try
        {
            var json = File.ReadAllText(ConfigPath);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
            config.Language = string.IsNullOrWhiteSpace(config.Language) ? DefaultLanguage : config.Language;
            config.Theme = string.IsNullOrWhiteSpace(config.Theme) ? DefaultTheme : config.Theme;
            config.Version = string.IsNullOrWhiteSpace(config.Version) ? DefaultVersion : config.Version;
            config.DeviceCode = string.IsNullOrWhiteSpace(config.DeviceCode) ? DefaultDeviceCode : config.DeviceCode;
            return config;
        }
        catch (JsonException)
        {
            return new AppConfig
            {
                Language = DefaultLanguage,
                Theme = DefaultTheme,
                Version = DefaultVersion,
                DeviceCode = DefaultDeviceCode
            };
        }
    }
}
