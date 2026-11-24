using System.IO;
using BasicConfig.Models;
using Common.Configuration;
using Common.Persistence;

namespace BasicConfig.Services;

/// <summary>缺失时创建空阀配置，现场接线由阀配置引用实际 IO 编号。</summary>
public sealed class SolenoidValveConfigService
{
    public SolenoidValveConfigService(string? machineDirectory = null) : this(machineDirectory, null)
    {
    }

    public SolenoidValveConfigService(string? machineDirectory, string? configPath)
    {
        _store = new JsonFileStore<List<SolenoidValveConfiguration>>(configPath ?? (machineDirectory is null
            ? AppPaths.SolenoidValveConfigFile : Path.Combine(machineDirectory, "SolenoidValveConfig.json")));
    }

    private readonly JsonFileStore<List<SolenoidValveConfiguration>> _store;
    public string ConfigPath => _store.FilePath;

    public List<SolenoidValveConfiguration> Load() => _store.Load();

    public void Save(List<SolenoidValveConfiguration> valves) => _store.Save(valves);

    /// <summary>Main 和 Tool 共用点位校验，只有唯一、启用且指定控制器的点可绑定电磁阀。</summary>
    public static IoPointConfiguration? FindEnabledPoint(IReadOnlyList<IoPointConfiguration> points, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var matches = points.Where(point => point is not null && string.Equals(point.Id?.Trim(), id.Trim(), StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        return matches.Length == 1 && matches[0].IsEnabled && !string.IsNullOrWhiteSpace(matches[0].ControllerId) ? matches[0] : null;
    }

    /// <summary>安装后补齐空文件，已有文件留到使用时读取和校验。</summary>
    public void EnsureCreated()
    {
        if (!File.Exists(ConfigPath)) Load();
    }
}
