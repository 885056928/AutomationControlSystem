using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Hardware.Models;
using RunTimeData.Models;

namespace Main.Startup;

/// <summary>按控制器归属分组后的启动数据，保持每份配置原有顺序；只有启用 IO 需要连接。</summary>
public sealed record ControllerConfiguration(string ControllerId, IReadOnlyList<AxisConfiguration> Axes,
    IReadOnlyList<IoPointConfiguration> Inputs, IReadOnlyList<IoPointConfiguration> Outputs);

/// <summary>启动时读取并校验轴、IO 和控制器归属；全部配置通过后才允许创建驱动。</summary>
public sealed class MotionStartupConfiguration(AxisConfigService? axes = null, IoConfigService? io = null)
{
    private readonly AxisConfigService _axes = axes ?? new();
    private readonly IoConfigService _io = io ?? new();
    public IReadOnlyList<ControllerConfiguration> Load()
    {
        var axes = _axes.Load(); var inputs = _io.LoadInputs(); var outputs = _io.LoadOutputs();
        if (axes.Any(axis => axis is null || axis.AxisNo < 0 || string.IsNullOrWhiteSpace(axis.AxisName) || string.IsNullOrWhiteSpace(axis.Type))
            || axes.Select(axis => axis.AxisNo).Distinct().Count() != axes.Count
            || axes.Select(axis => axis.AxisName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != axes.Count)
            throw new IOException("轴配置包含无效字段、重复编号或名称。");
        ValidateIo(inputs, "输入", _io.InputConfigPath); ValidateIo(outputs, "输出", _io.OutputConfigPath);
        var required = axes.Select(axis => (Id: axis.ControllerId, Item: axis.AxisName))
            .Concat(inputs.Concat(outputs).Where(point => point.IsEnabled).Select(point => (Id: point.ControllerId, Item: point.Id))).ToArray();
        var missing = required.FirstOrDefault(item => string.IsNullOrWhiteSpace(item.Id));
        if (missing.Item is not null) throw new IOException($"{missing.Item} 未指定 ControllerId，请在 Tool 配置中填写控制器标识。");
        var ids = required.Select(item => item.Id.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return ids.Select(id => new ControllerConfiguration(id,
            axes.Where(axis => string.Equals(axis.ControllerId.Trim(), id, StringComparison.OrdinalIgnoreCase)).ToArray(),
            inputs.Where(point => point.IsEnabled && string.Equals(point.ControllerId?.Trim(), id, StringComparison.OrdinalIgnoreCase)).ToArray(),
            outputs.Where(point => point.IsEnabled && string.Equals(point.ControllerId?.Trim(), id, StringComparison.OrdinalIgnoreCase)).ToArray())).ToArray();
    }
    private static void ValidateIo(List<IoPointConfiguration> points, string direction, string path)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < points.Count; index++)
        {
            var point = points[index];
            var location = $"{direction} IO 配置 {path} 第 {index + 1} 项";
            if (point is null) throw new IOException($"{location}为空点位。");
            if (string.IsNullOrWhiteSpace(point.Id)) throw new IOException($"{location}编号为空。");
            if (!ids.Add(point.Id)) throw new IOException($"{location}重复编号：{point.Id}。");
            // 原始现场 XML 允许名称为空，控制器按 ID 寻址，不能让显示字段阻断有效点位初始化。
        }
    }
    /// <summary>仅显式配置 Simulation 时使用仿真；优易控地址在连接前完成格式校验。</summary>
    public IReadOnlyList<MotionControllerRegistration> CreateDefaultRegistrations() => CreateRegistrations(
        new Dictionary<string, Func<ControllerConfiguration, IMotionController>>(StringComparer.OrdinalIgnoreCase)
        {
            ["YK_Ethercat"] = group => new YkEthercatMotionController(
                group.Axes.ToDictionary(axis => axis.AxisName, axis => checked((uint)axis.AxisNo), StringComparer.OrdinalIgnoreCase),
                group.Inputs.Select(point => new YkIoPointBinding(point.Id, DigitalIoDirection.Input, YkIoAddress.Parse(point.Id, false)))
                    .Concat(group.Outputs.Select(point => new YkIoPointBinding(point.Id, DigitalIoDirection.Output, YkIoAddress.Parse(point.Id, true)))).ToArray()),
            ["Simulation"] = group => new SimulationMotionController(
                group.Axes.Select(axis => new AxisRuntimeState { AxisId = axis.AxisName, AxisNo = axis.AxisNo, DisplayName = axis.AxisName }),
                group.Inputs.Select(point => new DigitalIoRuntimeState { PointId = point.Id, DisplayName = point.Name, Direction = DigitalIoDirection.Input })
                    .Concat(group.Outputs.Select(point => new DigitalIoRuntimeState { PointId = point.Id, DisplayName = point.Name, Direction = DigitalIoDirection.Output })))
        });

    /// <summary>工厂只构造对象，不允许连接硬件；连接和回收统一交给 ConfiguredMotionController。</summary>
    public IReadOnlyList<MotionControllerRegistration> CreateRegistrations(IReadOnlyDictionary<string, Func<ControllerConfiguration, IMotionController>> factories)
    {
        var groups = Load();
        var available = new Dictionary<string, Func<ControllerConfiguration, IMotionController>>(factories, StringComparer.OrdinalIgnoreCase);
        // 禁止在未知控制器出现前先创建其他驱动，更不能自动回退到仿真掩盖配置错误。
        foreach (var group in groups)
            if (!available.ContainsKey(group.ControllerId)) throw new IOException($"未支持的控制器标识：{group.ControllerId}");
        return groups.Select(group => new MotionControllerRegistration(group.ControllerId, available[group.ControllerId](group),
            group.Axes.Select(axis => axis.AxisName).ToArray(), group.Outputs.Select(point => point.Id).ToArray())).ToArray();
    }
}
