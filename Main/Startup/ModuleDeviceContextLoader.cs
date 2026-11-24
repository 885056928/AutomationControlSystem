using System.IO;
using BasicConfig.Models;
using BasicConfig.Services;
using Common.Logging;
using Hardware.Models;
using Motion.Models;
using Motion.Services;
using RunTimeData.Models;

namespace Main.Startup;

/// <summary>运控连接确认后，为业务模块组装同一份设备上下文。</summary>
public sealed class ModuleDeviceContextLoader
{
    public ModuleDeviceContextLoader(ILogService? logs = null, SolenoidValveConfigService? valves = null,
        IoConfigService? io = null, TeachPointConfigService? teach = null)
    {
        _logs = logs;
        _valves = valves ?? new SolenoidValveConfigService();
        _io = io ?? new IoConfigService();
        _teach = teach ?? new TeachPointConfigService();
    }

    private readonly ILogService? _logs;
    private readonly SolenoidValveConfigService _valves;
    private readonly IoConfigService _io;
    private readonly TeachPointConfigService _teach;

    public ModuleDeviceContext Load(MotionControlManager manager)
    {
        var snapshot = manager.RuntimeDataStore.Current;
        return new ModuleDeviceContext(manager, LoadValves(snapshot), LoadTeachPoints(snapshot));
    }

    private Dictionary<string, SolenoidValveControl> LoadValves(MotionRuntimeSnapshot snapshot)
    {
        var valves = new Dictionary<string, SolenoidValveControl>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(_valves.ConfigPath)) return valves;
            var configurations = _valves.LoadExisting();
            if (configurations.Any(valve => valve is null)) throw new IOException("电磁阀配置包含空项。");
            var enabled = configurations.Where(valve => valve.IsEnabled).ToArray();
            if (enabled.Length == 0) return valves;
            var inputs = _io.LoadExistingInputs();
            var outputs = _io.LoadExistingOutputs();
            foreach (var valve in enabled)
            {
                var binding = SolenoidValveConfigService.ResolveEnabledBinding(valve, enabled, inputs, outputs, out var error);
                if (binding is not { } points)
                {
                    _logs?.Alarm("模块电磁阀配置无效", "ModuleStartup", new { valve.Id, Reason = error });
                    continue;
                }
                var control = new SolenoidValveControl(ToIoPoint(points.Output), ToIoPoint(points.Extended), ToIoPoint(points.Retracted),
                    valve.ExtendOn!.Value, TimeSpan.FromMilliseconds(valve.TimeoutMs));
                var state = control.ReadState(snapshot);
                if (state.Output is null || state.Extended is null || state.Retracted is null)
                {
                    _logs?.Alarm("模块电磁阀 IO 映射未确认", "ModuleStartup", new { valve.Id });
                    continue;
                }
                valves.Add(valve.Id.Trim(), control);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // 可选设备配置原本不影响主模块启动；保留原错误并使该类设备不可用。
            _logs?.Alarm("模块电磁阀配置加载失败", "ModuleStartup", new { _valves.ConfigPath }, error);
        }
        return valves;
    }

    private Dictionary<string, ModuleTeachPoint> LoadTeachPoints(MotionRuntimeSnapshot snapshot)
    {
        var points = new Dictionary<string, ModuleTeachPoint>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(_teach.ConfigPath)) return points;
            foreach (var point in _teach.LoadExisting())
            {
                var identity = new TeachAxis(point.AxisName, point.AxisNo, point.ControllerId);
                var axes = snapshot.Axes.Where(axis => string.Equals(axis.AxisId, identity.AxisName, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                if (axes.Length != 1 || axes[0].AxisNo != identity.AxisNo ||
                    !string.Equals(axes[0].ControllerId, identity.ControllerId, StringComparison.OrdinalIgnoreCase))
                {
                    _logs?.Alarm("模块示教点轴映射未确认", "ModuleStartup", new { point.Name, point.AxisName });
                    continue;
                }

                var motion = point.Motion;
                var request = new AxisManualMotionRequest(axes[0].AxisId, AxisManualMotionMode.Absolute, point.Position, Motion: new AxisMotionParameters
                {
                    Velocity = motion.Velocity, StartVelocity = motion.StartVelocity, StopVelocity = motion.StopVelocity,
                    Acceleration = motion.Acceleration, Deceleration = motion.Deceleration, AccelerationJerk = motion.AccelerationJerk,
                    DecelerationJerk = motion.DecelerationJerk
                });
                points.Add(point.Name.Trim(), new ModuleTeachPoint(identity, request, TimeSpan.FromSeconds(point.TimeoutSeconds)));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _logs?.Alarm("模块示教点位配置加载失败", "ModuleStartup", new { _teach.ConfigPath }, error);
        }
        return points;
    }

    private static SolenoidValveControl.IoPoint ToIoPoint(IoPointConfiguration point) => new(point.Id.Trim(), point.ControllerId.Trim(), point.Reverse);
}
