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

    public List<SolenoidValveConfiguration> LoadExisting() => _store.LoadExisting();

    public void Save(List<SolenoidValveConfiguration> valves) => _store.Save(valves);

    /// <summary>Main 和 Tool 共用点位校验，只有唯一、启用且指定控制器的点可绑定电磁阀。</summary>
    public static IoPointConfiguration? FindEnabledPoint(IReadOnlyList<IoPointConfiguration> points, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var matches = points.Where(point => point is not null && SameId(point.Id, id))
            .Take(2).ToArray();
        return matches.Length == 1 && matches[0].IsEnabled && !string.IsNullOrWhiteSpace(matches[0].ControllerId) ? matches[0] : null;
    }

    /// <summary>界面和业务模块共用启用阀的唯一性与接线校验。</summary>
    public static (IoPointConfiguration Output, IoPointConfiguration Extended, IoPointConfiguration Retracted)? ResolveEnabledBinding(
        SolenoidValveConfiguration valve, IReadOnlyList<SolenoidValveConfiguration> enabled,
        IReadOnlyList<IoPointConfiguration> inputs, IReadOnlyList<IoPointConfiguration> outputs, out string error)
    {
        if (!valve.IsEnabled || string.IsNullOrWhiteSpace(valve.Id) || string.IsNullOrWhiteSpace(valve.Name) ||
            !valve.ExtendOn.HasValue || valve.TimeoutMs <= 0)
        {
            error = "请填写阀编号、名称、伸出逻辑输出值及有效的到位超时。";
            return null;
        }
        if (enabled.Count(item => SameId(item.Id, valve.Id) || SameId(item.OutputId, valve.OutputId)) > 1)
        {
            error = "已启用的电磁阀编号或输出点位重复。";
            return null;
        }

        var output = FindEnabledPoint(outputs, valve.OutputId);
        var extended = FindEnabledPoint(inputs, valve.ExtendedInputId);
        var retracted = FindEnabledPoint(inputs, valve.RetractedInputId);
        if (output is null || extended is null || retracted is null || SameId(extended.Id, retracted.Id))
        {
            error = "请配置一个已启用的输出和两个不同且已启用的到位输入。";
            return null;
        }

        error = string.Empty;
        return (output, extended, retracted);
    }

    private static bool SameId(string? first, string? second) => string.Equals(first?.Trim(), second?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>安装后补齐空文件，已有文件留到使用时读取和校验。</summary>
    public void EnsureCreated()
    {
        if (!File.Exists(ConfigPath)) Load();
    }
}
