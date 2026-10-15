using System.IO;
using System.Globalization;
using BasicConfig.Models;
using Common.Configuration;
using Common.Persistence;

namespace BasicConfig.Services;

/// <summary>按轴编号分别加载和原子保存速度文件，不覆盖已有配置或自动删除离线轴文件。</summary>
public sealed class AxisSpeedConfigService
{
    /// <summary>速度文件目录，默认程序目录 Config/Machine/AxisSpeed。</summary>
    public string DirectoryPath { get; }

    /// <param name="machineDirectory">设备配置目录；未指定时沿用 AxisConfig.json 所在目录。</param>
    public AxisSpeedConfigService(string? machineDirectory = null)
    {
        DirectoryPath = Path.GetFullPath(Path.Combine(machineDirectory ?? Path.GetDirectoryName(AppPaths.AxisConfigFile)!, "AxisSpeed"));
    }

    /// <summary>按稳定编号定位文件，名称变更不会产生另一个速度文件。</summary>
    public string GetConfigPath(int axisNo)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(axisNo);
        return Path.Combine(DirectoryPath, "Axis" + axisNo.ToString(CultureInfo.InvariantCulture) + "Speed.json");
    }

    /// <summary>为清单中缺失的轴创建文件；已有配置只读取校验，损坏或编号不一致时报告错误并保留原文件。</summary>
    public void EnsureCreated(IEnumerable<AxisConfiguration> axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        var list = axes.ToList();
        // 先检查整个清单，避免遇到重复或非法轴编号后才发现已生成部分文件。
        if (list.Any(axis => axis is null || axis.AxisNo < 0 || string.IsNullOrWhiteSpace(axis.AxisName)) ||
            list.Select(axis => axis.AxisNo).Distinct().Count() != list.Count)
            throw new ArgumentException("轴清单包含空轴、无效编号/名称或重复编号。", nameof(axes));
        foreach (var axis in list) Load(axis);
    }

    /// <summary>读取单轴文件；仅缺失时创建速度均未配置的文件，不臆测现场运动速度。</summary>
    public AxisSpeedConfiguration Load(AxisConfiguration axis)
    {
        ArgumentNullException.ThrowIfNull(axis);
        var store = new JsonFileStore<AxisSpeedConfiguration>(GetConfigPath(axis.AxisNo));
        if (string.IsNullOrWhiteSpace(axis.AxisName)) throw new ArgumentException("轴名称不能为空。", nameof(axis));
        var configuration = store.Load(() => new AxisSpeedConfiguration { AxisNo = axis.AxisNo, AxisName = axis.AxisName });
        if (configuration.AxisNo != axis.AxisNo) throw new IOException($"速度文件中的轴编号与目标轴不一致：{store.FilePath}");
        try { Validate(configuration); }
        catch (ArgumentException error) { throw new IOException($"轴速度配置无效：{store.FilePath}", error); }
        return configuration;
    }

    /// <summary>保存单轴速度，不影响其他轴；非法值在写文件前拒绝。</summary>
    public void Save(AxisSpeedConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        Validate(configuration);
        new JsonFileStore<AxisSpeedConfiguration>(GetConfigPath(configuration.AxisNo)).Save(configuration);
    }

    private static void Validate(AxisSpeedConfiguration configuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(configuration.AxisNo);
        if (string.IsNullOrWhiteSpace(configuration.AxisName)) throw new ArgumentException("轴名称不能为空。");
        if (configuration.Home is null) throw new ArgumentException("回原参数子项不能为空。");
        if (configuration.Home.Acceleration is <= 0) throw new ArgumentException("已配置的回原加速度必须大于零。");
        ValidateMotion(configuration.Relative, "相对运动");
        ValidateMotion(configuration.Absolute, "绝对运动");
        ValidateMotion(configuration.Velocity, "速度运动");
        var velocities = new[] { configuration.Home.SearchVelocity, configuration.Home.CrawlVelocity, configuration.JogVelocity };
        if (velocities.Any(value => value.HasValue && value.Value <= 0))
            throw new ArgumentException("已配置的轴速度必须大于零；尚未配置请使用 null。");
    }

    private static void ValidateMotion(AxisMotionConfiguration? motion, string name)
    {
        if (motion is null) throw new ArgumentException(name + "参数子项不能为空。");
        if (motion.Velocity is <= 0 || motion.Acceleration is <= 0 || motion.Deceleration is <= 0)
            throw new ArgumentException(name + "已配置的运行速度、加速度和减速度必须大于零。");
        var nonNegative = new[] { motion.StartVelocity, motion.StopVelocity, motion.AccelerationJerk, motion.DecelerationJerk };
        if (nonNegative.Any(value => value is < 0))
            throw new ArgumentException(name + "启动/停止速度和加速/减速段变加速度不能为负。");
    }

}
