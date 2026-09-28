using System.IO;
using Common.Configuration;
using Common.Models;
using Common.Persistence;

namespace Common.Services;

public sealed class AppConfigService
{
    private const string DefaultLanguage = "zh-CN";
    private const string DefaultTheme = "Dark";
    private const string DefaultVersion = "1.0.0";
    private const string DefaultDeviceCode = "DEVICE-001";
    private const string DefaultLogDirectory = "Logs";
    private const int DefaultLogRetentionDays = 30;
    private const int DefaultLogMaxSizeMb = 1024;

    private readonly JsonFileStore<AppConfig> _store;

    public AppConfigService(string? configPath = null)
    {
        configPath ??= AppPaths.AppConfigFile;

        _store = new JsonFileStore<AppConfig>(configPath);
        Current = Load();
    }

    public string ConfigPath => _store.FilePath;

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

    public void SetLogSettings(string logDirectory, int retentionDays, int maxSizeMb)
    {
        Current.LogDirectory = string.IsNullOrWhiteSpace(logDirectory) ? DefaultLogDirectory : logDirectory.Trim();
        Current.LogRetentionDays = Math.Max(1, retentionDays);
        Current.LogMaxSizeMb = Math.Max(1, maxSizeMb);
        Save();
    }

    public void SetDeviceCode(string deviceCode)
    {
        Current.DeviceCode = deviceCode;
        Save();
    }

    public void Save()
    {
        _store.Save(Current);
    }

    private AppConfig Load()
    {
        var config = _store.Load(CreateDefault);
        config.Language = string.IsNullOrWhiteSpace(config.Language) ? DefaultLanguage : config.Language;
        config.Theme = string.IsNullOrWhiteSpace(config.Theme) ? DefaultTheme : config.Theme;
        config.Version = string.IsNullOrWhiteSpace(config.Version) ? DefaultVersion : config.Version;
        config.DeviceCode = string.IsNullOrWhiteSpace(config.DeviceCode) ? DefaultDeviceCode : config.DeviceCode;
        config.LogDirectory = string.IsNullOrWhiteSpace(config.LogDirectory) ? DefaultLogDirectory : config.LogDirectory.Trim();
        config.LogRetentionDays = Math.Max(1, config.LogRetentionDays);
        config.LogMaxSizeMb = Math.Max(1, config.LogMaxSizeMb);
        return config;
    }

    private static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            Language = DefaultLanguage,
            Theme = DefaultTheme,
            Version = DefaultVersion,
            DeviceCode = DefaultDeviceCode,
            LogDirectory = DefaultLogDirectory,
            LogRetentionDays = DefaultLogRetentionDays,
            LogMaxSizeMb = DefaultLogMaxSizeMb
        };
    }
}
