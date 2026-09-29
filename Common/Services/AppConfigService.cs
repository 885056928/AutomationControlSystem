using System.IO;
using System.Text.Json;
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

    private JsonFileStore<AppConfig> _store;
    private readonly string _bootstrapPath;

    public AppConfigService(string? configPath = null)
    {
        var legacyPath = configPath is null ? AppPaths.LegacyAppConfigFile : null;
        configPath ??= AppPaths.AppConfigFile;

        _bootstrapPath = Path.GetFullPath(configPath);
        _store = new JsonFileStore<AppConfig>(configPath, legacyPath);
        Current = Load();
        var actualPath = ResolvePath(Current.SoftwareConfigPath);
        if (!SamePath(actualPath, _bootstrapPath))
        {
            if (!File.Exists(actualPath)) throw new FileNotFoundException("Software configuration was not found.", actualPath);
            _store = new JsonFileStore<AppConfig>(actualPath);
            Current = Load();
        }
        Current.SoftwareConfigPath = ConfigPath;
    }

    public string ConfigPath => _store.FilePath;

    public AppConfig Current { get; private set; }
    public string MachineConfigPath => ResolvePath(Current.MachineConfigPath);
    public string RecipeConfigPath => ResolvePath(Current.RecipeConfigPath);
    public static string ResolvePath(string path) => Path.GetFullPath(path.Trim(), AppContext.BaseDirectory);
    private static bool SamePath(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    public void SavePaths(string softwarePath, string machinePath, string recipePath, string logDirectory)
    {
        ValidatePaths(softwarePath, machinePath, recipePath, logDirectory);
        var software = ResolvePath(softwarePath);
        var machine = ResolvePath(machinePath);
        var recipe = ResolvePath(recipePath);
        var logs = ResolvePath(logDirectory);
        var next = JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(Current))!;
        next.SoftwareConfigPath = software;
        next.MachineConfigPath = machine;
        next.RecipeConfigPath = recipe;
        next.LogDirectory = logs;
        var created = new List<string>();
        try
        {
            CopyConfiguration(MachineConfigPath, machine, created);
            CopyConfiguration(RecipeConfigPath, recipe, created);
            Directory.CreateDirectory(logs);
            var target = new JsonFileStore<AppConfig>(software);
            target.Save(next);
            if (!SamePath(software, ConfigPath) && !SamePath(software, _bootstrapPath)) created.Add(software);
            if (!SamePath(software, ConfigPath) && !SamePath(software, _bootstrapPath))
            {
                // 迁移后在固定启动路径保留定位信息，使下次启动能够找到新的软件配置。
                new JsonFileStore<SoftwareConfigLocator>(_bootstrapPath).Save(new SoftwareConfigLocator { SoftwareConfigPath = software });
            }
            _store = target;
            Current = next;
        }
        catch
        {
            foreach (var file in created)
            {
                try { File.Delete(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    public void ValidatePaths(string softwarePath, string machinePath, string recipePath, string logDirectory)
    {
        if (new[] { softwarePath, machinePath, recipePath, logDirectory }.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("All paths are required.");
        var software = ResolvePath(softwarePath);
        var machine = ResolvePath(machinePath);
        var recipe = ResolvePath(recipePath);
        var logs = ResolvePath(logDirectory);
        var files = new[] { software, machine, recipe };
        if (files.Any(file => !string.Equals(Path.GetExtension(file), ".json", StringComparison.OrdinalIgnoreCase)) ||
            files.Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length ||
            SamePath(machine, _bootstrapPath) || SamePath(recipe, _bootstrapPath) ||
            files.Concat(new[] { _bootstrapPath, ConfigPath, MachineConfigPath, RecipeConfigPath }).Any(file => SamePath(file, logs) ||
                file.StartsWith(Path.EndsInDirectorySeparator(logs) ? logs : logs + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                logs.StartsWith(file + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) ||
            files.Any(file => files.Any(other => !SamePath(file, other) && other.StartsWith(file + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))))
            throw new ArgumentException("Configuration paths must be distinct JSON files.");
        if (Directory.Exists(software) || Directory.Exists(machine) || Directory.Exists(recipe) || File.Exists(logs))
            throw new IOException("A file or directory conflicts with the selected paths.");
        if (!SamePath(software, ConfigPath) && !SamePath(software, _bootstrapPath) && File.Exists(software))
            throw new IOException("The software configuration destination already exists.");
        ValidateDestination(MachineConfigPath, machine);
        ValidateDestination(RecipeConfigPath, recipe);

    }

    private static void ValidateDestination(string source, string destination)
    {
        if (!SamePath(source, destination) && File.Exists(destination))
            throw new IOException("The configuration destination already exists.");
    }

    private static void CopyConfiguration(string source, string destination, List<string> created)
    {
        if (SamePath(source, destination) || !File.Exists(source)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var input = File.OpenRead(source);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        created.Add(destination);
        input.CopyTo(output);
        output.Flush(flushToDisk: true);
    }

    private sealed class SoftwareConfigLocator
    {
        public string SoftwareConfigPath { get; set; } = string.Empty;
    }

    public void SetLanguage(string language)
    {
        UpdateAndSave(next => next.Language = language);
    }

    public void SetTheme(bool lightTheme)
    {
        UpdateAndSave(next => next.Theme = lightTheme ? "Light" : "Dark");
    }

    public void SetVersion(string version)
    {
        UpdateAndSave(next => next.Version = version);
    }

    public void SetLogSettings(string logDirectory, int retentionDays, int maxSizeMb)
    {
        UpdateAndSave(next =>
        {
            next.LogDirectory = string.IsNullOrWhiteSpace(logDirectory) ? DefaultLogDirectory : logDirectory.Trim();
            next.LogRetentionDays = Math.Max(1, retentionDays);
            next.LogMaxSizeMb = Math.Max(1, maxSizeMb);
        });
    }

    public void SetDeviceCode(string deviceCode)
    {
        UpdateAndSave(next => next.DeviceCode = deviceCode);
    }

    private void UpdateAndSave(Action<AppConfig> update)
    {
        // 与路径保存保持一致：先持久化独立副本，成功后才发布内存状态。
        // 保存失败不会让后续无关设置意外写入本次未生效的值。
        var next = JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(Current))!;
        update(next);
        _store.Save(next);
        Current = next;
    }

    public void Save()
    {
        _store.Save(Current);
    }

    private AppConfig Load()
    {
        var config = _store.Load(CreateDefault);
        config.SoftwareConfigPath = string.IsNullOrWhiteSpace(config.SoftwareConfigPath) ? ConfigPath : config.SoftwareConfigPath;
        config.MachineConfigPath = string.IsNullOrWhiteSpace(config.MachineConfigPath) ? "Config/Machine/SystemConfig.json" : config.MachineConfigPath;
        config.RecipeConfigPath = string.IsNullOrWhiteSpace(config.RecipeConfigPath) ? "Config/Recipe/RecipeConfig1.json" : config.RecipeConfigPath;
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
