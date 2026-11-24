using System.Collections.Frozen;
using Motion.Services;
using RunTimeData.Models;

namespace Motion.Models;

/// <summary>登录会话内由主模块和所属工位共享的设备对象。控制器资源仍由运控会话管理。</summary>
public sealed class ModuleDeviceContext
{
    public ModuleDeviceContext(MotionControlManager? motion = null,
        IEnumerable<KeyValuePair<string, SolenoidValveControl>>? solenoidValves = null,
        IEnumerable<KeyValuePair<string, ModuleTeachPoint>>? teachPoints = null)
    {
        Motion = motion;
        SolenoidValves = solenoidValves?.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)
            ?? FrozenDictionary<string, SolenoidValveControl>.Empty;
        TeachPoints = teachPoints?.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)
            ?? FrozenDictionary<string, ModuleTeachPoint>.Empty;
    }

    internal static ModuleDeviceContext Empty { get; } = new();

    /// <summary>复用已连接的运控管理器，未注入设备的独立模块可用空上下文运行。</summary>
    public MotionControlManager? Motion { get; }

    /// <summary>读取同一帧轴和 IO 时先保存此快照，再从中取所需数据。</summary>
    public MotionRuntimeSnapshot Snapshot => Motion?.RuntimeDataStore.Current ?? MotionRuntimeSnapshot.Empty;

    public IReadOnlyList<AxisRuntimeState> Axes => Snapshot.Axes;
    public IReadOnlyList<DigitalIoRuntimeState> IoPoints => Snapshot.DigitalIo.Points;
    public IReadOnlyDictionary<string, SolenoidValveControl> SolenoidValves { get; }
    public IReadOnlyDictionary<string, ModuleTeachPoint> TeachPoints { get; }
}

/// <summary>示教点绑定的轴、绝对运动参数和到位超时。</summary>
public sealed record ModuleTeachPoint(TeachAxis Axis, AxisManualMotionRequest Request, TimeSpan Timeout);
