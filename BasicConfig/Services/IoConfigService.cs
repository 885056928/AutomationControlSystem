using System.IO;
using BasicConfig.Models;
using Common.Configuration;
using Common.Persistence;

namespace BasicConfig.Services;

/// <summary>分别加载和保存输入、输出 IO 配置，缺失时创建默认文件。</summary>
public sealed class IoConfigService
{
    private readonly JsonFileStore<List<IoPointConfiguration>> _inputs;
    private readonly JsonFileStore<List<IoPointConfiguration>> _outputs;

    /// <param name="machineDirectory">设备配置目录；未指定时使用程序目录的 Config/Machine。</param>
    public IoConfigService(string? machineDirectory = null) : this(machineDirectory, null, null) { }

    /// <param name="machineDirectory">未指定文件路径时使用的设备配置目录。</param>
    /// <param name="inputConfigPath">输入配置的完整文件路径，指定后不再拼接默认文件名。</param>
    /// <param name="outputConfigPath">输出配置的完整文件路径，指定后不再拼接默认文件名。</param>
    public IoConfigService(string? machineDirectory, string? inputConfigPath, string? outputConfigPath)
    {
        _inputs = new JsonFileStore<List<IoPointConfiguration>>(inputConfigPath ?? (machineDirectory is null
            ? AppPaths.InputConfigFile : Path.Combine(machineDirectory, "InputConfig.json")));
        _outputs = new JsonFileStore<List<IoPointConfiguration>>(outputConfigPath ?? (machineDirectory is null
            ? AppPaths.OutputConfigFile : Path.Combine(machineDirectory, "OutputConfig.json")));
    }

    public string InputConfigPath => _inputs.FilePath;
    public string OutputConfigPath => _outputs.FilePath;
    public List<IoPointConfiguration> LoadInputs() => _inputs.Load(CreateDefaultInputs);
    public List<IoPointConfiguration> LoadOutputs() => _outputs.Load(CreateDefaultOutputs);
    /// <summary>读取已有输入点，缺失时保留现场文件状态。</summary>
    public List<IoPointConfiguration> LoadExistingInputs() => _inputs.LoadExisting();
    /// <summary>读取已有输出点，缺失时保留现场文件状态。</summary>
    public List<IoPointConfiguration> LoadExistingOutputs() => _outputs.LoadExisting();
    public void SaveInputs(List<IoPointConfiguration> points) => _inputs.Save(points);
    public void SaveOutputs(List<IoPointConfiguration> points) => _outputs.Save(points);

    // 按用户指定的示例与文件归属创建默认值，不根据 I/Q 或 DI/DO 名称自动调整方向。
    public static List<IoPointConfiguration> CreateDefaultOutputs() =>
    [
        new() { Id = "I0000.00", Name = "DI_StartButton", Description = "START按钮", Group = "Main", Tube = "1-DI0", Reverse = false, IsEnabled = true }
    ];

    public static List<IoPointConfiguration> CreateDefaultInputs() =>
    [
        new() { Id = "Q0000.00", Name = "DO_StartButtonLight", Description = "START按钮灯", Group = "Main", Tube = "1-DO0", Reverse = false, IsEnabled = true }
    ];
}
