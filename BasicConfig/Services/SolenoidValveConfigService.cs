using System.IO;
using BasicConfig.Models;
using Common.Configuration;
using Common.Persistence;

namespace BasicConfig.Services;

/// <summary>缺失时创建空阀配置，现场接线由阀配置引用实际 IO 编号。</summary>
public sealed class SolenoidValveConfigService
{
    public SolenoidValveConfigService(string? machineDirectory = null)
    {
        ConfigPath = machineDirectory is null ? AppPaths.SolenoidValveConfigFile : Path.Combine(machineDirectory, "SolenoidValveConfig.json");
        _store = new JsonFileStore<List<SolenoidValveConfiguration>>(ConfigPath);
    }

    private readonly JsonFileStore<List<SolenoidValveConfiguration>> _store;
    public string ConfigPath { get; }

    public List<SolenoidValveConfiguration> Load() => _store.Load();

    /// <summary>安装后补齐空文件，已有文件留到使用时读取和校验。</summary>
    public void EnsureCreated()
    {
        if (!File.Exists(ConfigPath)) Load();
    }
}
