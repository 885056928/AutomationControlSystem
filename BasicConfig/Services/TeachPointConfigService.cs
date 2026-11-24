using System.IO;
using System.Security.Cryptography;
using System.Text;
using BasicConfig.Models;
using Common.Configuration;
using Common.Persistence;

namespace BasicConfig.Services;

/// <summary>主程序和维护工具共用示教点配置，缺失时只创建空列表。</summary>
public sealed class TeachPointConfigService
{
    public TeachPointConfigService(string? configPath = null)
    {
        _store = new JsonFileStore<List<TeachPointConfiguration>>(configPath ?? AppPaths.TeachPointConfigFile);
        if (!string.Equals(Path.GetFileName(ConfigPath), FileName, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"请选择 {FileName} 文件。", nameof(configPath));
    }

    public const string FileName = "TeachPointConfig.json";
    private readonly JsonFileStore<List<TeachPointConfiguration>> _store;
    public string ConfigPath => _store.FilePath;

    public void EnsureCreated()
    {
        if (File.Exists(ConfigPath)) return;
        using var gate = EnterWriteLock();
        try
        {
            if (!File.Exists(ConfigPath)) _store.Load();
        }
        finally
        {
            gate.ReleaseMutex();
        }
    }

    public List<TeachPointConfiguration> LoadExisting()
    {
        var points = _store.LoadExisting();
        Validate(points);
        return points;
    }

    /// <summary>在同一文件的跨进程锁内比较编辑前的版本并保存，避免 Main 和 Tool 互相覆盖。</summary>
    public string Save(List<TeachPointConfiguration> points, string loadedText)
    {
        Validate(points);
        using var gate = EnterWriteLock();
        try
        {
            if (File.ReadAllText(ConfigPath) != loadedText) throw new IOException("示教文件已变更，请重新加载。");
            _store.Save(points);
            return File.ReadAllText(ConfigPath);
        }
        finally
        {
            gate.ReleaseMutex();
        }
    }

    private Mutex EnterWriteLock()
    {
        var pathHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ConfigPath.ToUpperInvariant())));
        var mutex = new Mutex(false, "AutomationControlSystem.TeachPoint." + pathHash);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(1))) throw new IOException("另一程序正在保存示教配置，请稍后重试。");
            return mutex;
        }
        catch (AbandonedMutexException)
        {
            // 前一个进程中断后已接管锁，仍需按文件的实际内容校验编辑版本。
            return mutex;
        }
        catch
        {
            mutex.Dispose();
            throw;
        }
    }

    public IReadOnlyList<AxisConfiguration> LoadAxes()
    {
        var axes = new AxisConfigService(Path.GetDirectoryName(ConfigPath)).LoadExisting();
        if (axes.Any(axis => axis is null || axis.AxisNo < 0 || string.IsNullOrWhiteSpace(axis.AxisName)) ||
            axes.Select(axis => axis.AxisName.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != axes.Count)
            throw new IOException("轴配置包含空项、无效轴号或重复轴名称。");
        return axes.Where(axis => !string.IsNullOrWhiteSpace(axis.ControllerId)).ToArray();
    }

    public static bool MatchesAxis(TeachPointConfiguration point, AxisConfiguration axis) =>
        point.AxisNo == axis.AxisNo && string.Equals(point.AxisName, axis.AxisName, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(point.ControllerId, axis.ControllerId.Trim(), StringComparison.OrdinalIgnoreCase);

    private static void Validate(IReadOnlyList<TeachPointConfiguration> points)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var point in points)
        {
            if (point is null || string.IsNullOrWhiteSpace(point.Name) || !names.Add(point.Name.Trim()) ||
                string.IsNullOrWhiteSpace(point.AxisName) || point.AxisNo < 0 || string.IsNullOrWhiteSpace(point.ControllerId) || point.TimeoutSeconds <= 0)
                throw new IOException("示教点名称、轴身份、超时必须有效，名称不能重复。");
            if (point.Motion is not { Velocity: > 0 } motion || motion.Acceleration is <= 0 || motion.Deceleration is <= 0 ||
                motion.StartVelocity is < 0 || motion.StopVelocity is < 0 || motion.AccelerationJerk is < 0 || motion.DecelerationJerk is < 0)
                throw new IOException($"示教点 {point.Name} 的速度或加减速参数无效。");
        }
    }
}
