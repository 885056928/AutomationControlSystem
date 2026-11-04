using System.IO;
using System.Globalization;
using BasicConfig.Models;
using Common.Configuration;
using Common.Persistence;

namespace BasicConfig.Services;

/// <summary>按轴名称分别加载和原子保存速度文件，不覆盖已有配置或自动删除离线轴文件。</summary>
public sealed class AxisSpeedConfigService
{
    /// <summary>速度文件目录，默认程序目录 Config/Machine/AxisSpeed。</summary>
    public string DirectoryPath { get; }

    /// <param name="machineDirectory">设备配置目录；未指定时沿用 AxisConfig.json 所在目录。</param>
    public AxisSpeedConfigService(string? machineDirectory = null)
    {
        DirectoryPath = Path.GetFullPath(Path.Combine(machineDirectory ?? Path.GetDirectoryName(AppPaths.AxisConfigFile)!, "AxisSpeed"));
    }

    /// <summary>按轴名称定位文件，非法文件名拒绝使用，不做字符替换以免名称碰撞。</summary>
    public string GetConfigPath(string axisName)
    {
        if (string.IsNullOrWhiteSpace(axisName) || axisName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("轴名称为空或包含非法文件名字符。", nameof(axisName));
        return Path.Combine(DirectoryPath, axisName + "Speed.json");
    }

    /// <summary>为清单中缺失的轴创建文件；已存在的新名称文件只读取校验；编号旧文件经校验后迁移，损坏或身份不一致时报错并保留原文件。</summary>
    public void EnsureCreated(IEnumerable<AxisConfiguration> axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        var list = axes.ToList();
        // 先检查整个清单，避免遇到重复或非法轴编号后才发现已生成部分文件。
        if (list.Any(axis => axis is null || axis.AxisNo < 0 || string.IsNullOrWhiteSpace(axis.AxisName)) ||
            list.Select(axis => axis.AxisNo).Distinct().Count() != list.Count ||
            list.Select(axis => axis.AxisName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
            throw new ArgumentException("轴清单包含空轴、无效编号/名称或重复编号/名称。", nameof(axes));
        foreach (var axis in list) GetConfigPath(axis.AxisName);
        foreach (var axis in list) Load(axis);
    }

    /// <summary>读取单轴文件；缺失时采用指定默认运动参数创建，保留已有配置。</summary>
    /// <param name="readOnly">为 true 时仅返回默认值或兼容读取旧文件，不创建、迁移或改写文件。</param>
    public AxisSpeedConfiguration Load(AxisConfiguration axis, bool readOnly = false)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentOutOfRangeException.ThrowIfNegative(axis.AxisNo);
        var path = GetConfigPath(axis.AxisName);
        var legacyPath = Path.Combine(DirectoryPath, "Axis" + axis.AxisNo.ToString(CultureInfo.InvariantCulture) + "Speed.json");
        var migrate = !File.Exists(path) && File.Exists(legacyPath);
        var store = new JsonFileStore<AxisSpeedConfiguration>(migrate ? legacyPath : path);
        var configuration = readOnly && !File.Exists(store.FilePath)
            ? CreateDefaults(axis)
            : readOnly ? store.LoadExisting() : store.Load(() => CreateDefaults(axis));
        if (configuration.AxisNo != axis.AxisNo || (!migrate && !string.Equals(configuration.AxisName, axis.AxisName, StringComparison.OrdinalIgnoreCase)))
            throw new IOException($"速度文件中的轴编号或名称与目标轴不一致：{store.FilePath}");
        // 编号旧文件先校验再迁移，避免将错误参数写入新文件；旧文件保留作为备份。
        if (migrate) configuration.AxisName = axis.AxisName;
        try { Validate(configuration); }
        catch (ArgumentException error) { throw new IOException($"轴速度配置无效：{store.FilePath}", error); }
        if (migrate && !readOnly) Save(configuration);
        return configuration;
    }

    /// <summary>保存单轴速度，不影响其他轴；非法值在写文件前拒绝。</summary>
    public void Save(AxisSpeedConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        Validate(configuration);
        var store = new JsonFileStore<AxisSpeedConfiguration>(GetConfigPath(configuration.AxisName));
        if (File.Exists(store.FilePath))
        {
            var existing = store.Load();
            if (existing.AxisNo != configuration.AxisNo || !string.Equals(existing.AxisName, configuration.AxisName, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"同名速度文件属于其他轴，拒绝覆盖：{store.FilePath}");
        }
        store.Save(configuration);
    }

    // 默认值来自用户指定的运动曲线，仅用于新建配置，不覆盖既有文件中的自定义值或显式未配置值。
    private static AxisSpeedConfiguration CreateDefaults(AxisConfiguration axis) => new()
    {
        AxisNo = axis.AxisNo,
        AxisName = axis.AxisName,
        Home = new() { SearchVelocity = 100m, CrawlVelocity = 10m, Acceleration = 10000m, Jerk = 1000000m },
        Relative = CreateMotionDefaults<AxisRelativeMotionConfiguration>(),
        Absolute = CreateMotionDefaults<AxisMotionConfiguration>(),
        Velocity = CreateMotionDefaults<AxisMotionConfiguration>(),
        JogVelocity = 100m
    };

    private static T CreateMotionDefaults<T>() where T : AxisMotionConfiguration, new() => new()
    {
        Velocity = 100m, StartVelocity = 0m, StopVelocity = 0m,
        Acceleration = 10000m, Deceleration = 10000m,
        AccelerationJerk = 1000000m, DecelerationJerk = 1000000m
    };

    private static void Validate(AxisSpeedConfiguration configuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(configuration.AxisNo);
        if (string.IsNullOrWhiteSpace(configuration.AxisName)) throw new ArgumentException("轴名称不能为空。");
        if (configuration.Home is null) throw new ArgumentException("回原参数子项不能为空。");
        if (configuration.Home.Acceleration is <= 0) throw new ArgumentException("已配置的回原加速度必须大于零。");
        ValidateMotion(configuration.Relative, "相对运动");
        ValidateMotion(configuration.Absolute, "绝对运动");
        ValidateMotion(configuration.Velocity, "速度运动");
        if (configuration.Jog is not null) ValidateMotion(configuration.Jog, "Jog 运动");
        if (configuration.Reciprocating is not null) ValidateMotion(configuration.Reciprocating, "往复运动");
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
