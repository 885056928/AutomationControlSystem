using System.IO;
using BasicConfig.Models;
using Common.Configuration;
using Common.Persistence;

namespace BasicConfig.Services;

/// <summary>加载与保存轴参数配置，复用项目现有的原子 JSON 保存机制。</summary>
public sealed class AxisConfigService
{
    private readonly JsonFileStore<List<AxisConfiguration>> _store;

    /// <param name="machineDirectory">设备配置目录；未指定时使用程序目录的 Config/Machine。</param>
    public AxisConfigService(string? machineDirectory = null) : this(machineDirectory, null) { }

    /// <param name="machineDirectory">未指定文件路径时使用的设备配置目录。</param>
    /// <param name="configPath">指定时加载和保存该完整文件路径，不再拼接默认文件名。</param>
    public AxisConfigService(string? machineDirectory, string? configPath)
    {
        _store = new JsonFileStore<List<AxisConfiguration>>(configPath ?? (machineDirectory is null
            ? AppPaths.AxisConfigFile : Path.Combine(machineDirectory, "AxisConfig.json")));
    }

    /// <summary>轴配置文件的完整路径。</summary>
    public string ConfigPath => _store.FilePath;

    /// <summary>读取轴配置；仅在文件缺失时创建示例，损坏文件由现有持久化机制报告并保留。</summary>
    public List<AxisConfiguration> Load() => _store.Load(CreateDefaults);

    /// <summary>读取已有轴清单，设备点位编辑时不创建示例轴。</summary>
    public List<AxisConfiguration> LoadExisting() => _store.LoadExisting();

    /// <summary>保存完整轴列表；允许空列表，不覆盖其他设备配置文件。</summary>
    public void Save(List<AxisConfiguration> axes) => _store.Save(axes);

    private static List<AxisConfiguration> CreateDefaults() =>
    [
        new() { AxisNo = 0, AxisName = "X", Description = "X方向移动轴", Group = "Main", Type = "EtelAxis" }
    ];
}
