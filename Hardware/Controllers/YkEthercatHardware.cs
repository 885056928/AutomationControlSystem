using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Hardware.Abstractions;
using Hardware.Diagnostics;
using Hardware.Models;
using YK_Ethercat;
using YK_Ethercat.Controls.Axis;
using YK_Ethercat.Controls.Core;
using YK_Ethercat.Controls.IO;
using YK_Ethercat.Controls.PDO;
using YK_Ethercat.Controls.SDO;
using YKCat2;

namespace Hardware.Controllers;

/// <summary>优易控本机 Runtime 适配器，封装 SDK 调用并回收诊断指令启动的运动；Motion 自行管理其运动任务。</summary>
public class YkEthercatHardware : IHardwareController
{
    public YkEthercatHardware() : this(new YkClient()) { }
    protected YkEthercatHardware(YkClient client) => _client = client;

    private readonly YkClient _client;
    private readonly object _diagnosticGate = new();
    private readonly HashSet<uint> _movingAxes = [];
    private volatile bool _connected;
    private volatile bool _controllerConnected;
    private bool _disposed;
    private IReadOnlyList<YkIoByteLocation>? _ioLocations;
    private static readonly IReadOnlyList<YkDiagnosticCommand> Catalog =
        new[] { ("Axis", typeof(YkAxis)), ("Io", typeof(YkIo)), ("System", typeof(YkSystem)), ("Pdo", typeof(YkPdo)), ("Sdo", typeof(YkSdo)) }
        .SelectMany(group => group.Item2.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName).OrderBy(method => method.Name, StringComparer.Ordinal)
            .Select(method => new YkDiagnosticCommand(group.Item1, method))).ToArray();
    public virtual string ControllerId => "YK_Ethercat";
    // UI 状态不得等待原生调用锁，只在连接生命周期边界更新快照。
    public virtual bool IsConnected => _connected;
    public virtual bool IsControllerConnected => _controllerConnected;
    public IReadOnlyList<YkDiagnosticCommand> Commands => Catalog;
    public static uint AxisCapacity => (uint)YKE_SYSTEM_DEFINE.YKE_AXIS_NUM;
    uint IHardwareController.AxisCapacity => AxisCapacity;
    // 扫描边界取 SDK 地址容量，不能作为实际接线或在线点数显示。
    public uint DigitalInputBitCapacity => (uint)YKE_SYSTEM_DEFINE.YKE_DIGITAL_INPUT_NUM;
    public uint DigitalOutputBitCapacity => (uint)YKE_SYSTEM_DEFINE.YKE_DIGITAL_OUTPUT_NUM;
    public static uint DigitalByteCapacity => (uint)YKE_SYSTEM_DEFINE.YKE_DIGITAL_INPUT_NUM / 8;
    /// <summary>选择本机控制器句柄，Runtime 通道由调用方单独打开。</summary>
    public virtual void AttachLocalController()
    {
        lock (_diagnosticGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _client.AttachLocalController();
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }
    /// <summary>打开已选控制器的 Runtime 通道。</summary>
    public virtual void OpenRuntimeChannel()
    {
        lock (_diagnosticGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _client.OpenRuntimeChannel();
                _ioLocations = null;
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }
    /// <summary>确认诊断指令启动的轴已停止后关闭 Runtime，保留控制器供重新打开。</summary>
    public virtual void CloseRuntimeChannel()
    {
        lock (_diagnosticGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                EnsureOwnedAxesStopped();
                _client.CloseRuntimeChannel();
                _movingAxes.Clear();
                _ioLocations = null;
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }
    public virtual void ConnectLocal()
    {
        lock (_diagnosticGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                _client.ConnectLocal();
                _ioLocations = null;
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }
    public virtual void Disconnect()
    {
        lock (_diagnosticGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                EnsureOwnedAxesStopped();
                _client.Disconnect();
                _movingAxes.Clear();
                _ioLocations = null;
            }
            finally
            {
                UpdateConnectionState();
            }
        }
    }
    /// <summary>通过已封装的厂商接口执行诊断命令，并记录本入口启动的轴运动以便安全释放。</summary>
    public virtual string ExecuteCommand(string key, string json)
    {
        lock (_diagnosticGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // 库版本由 DLL 本身提供，可以在 Runtime 通道打开之前查询。
            if (!IsConnected && key != "System.GetSysVersion") throw new InvalidOperationException("请先连接优易控 Runtime。");
            var command = Catalog.SingleOrDefault(item => item.Key == key) ?? throw new ArgumentException("不支持的测试指令：" + key);
            var arguments = command.ParseParameters(json);
            object target = command.Group switch
            {
                "Axis" => _client.Axis, "Io" => _client.Io, "System" => _client.System,
                "Pdo" => _client.Pdo, "Sdo" => _client.Sdo, _ => throw new ArgumentException("未知分类")
            };
            object? result;
            try
            {
                result = command.Method.Invoke(target, arguments);
            }
            catch (TargetInvocationException error) when (error.InnerException is not null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
            finally
            {
                // 冷复位改变通道可用性，成功与失败都以底层实际资源状态刷新快照。
                if (command.Key == "System.SysColdReset") UpdateConnectionState();
            }
            if (command.Group == "Axis" && command.Name is "StartHome" or "MoveAbsolute" or "MoveRelative" or "MoveAbsoluteEx" or "MoveRelativeEx" or "MoveVelocity" or "MoveVelocityEx")
                _movingAxes.Add((uint)arguments[0]!);
            if (command.Key == "System.SysColdReset")
                return "冷复位指令已接受，实时系统和 Runtime 将重启；请等待服务恢复后断开并重新连接控制器。";
            return command.Method.ReturnType == typeof(void)
                ? "SDK 已接受指令，请使用相应读取指令确认实际状态。"
                : JsonSerializer.Serialize(result, command.Method.ReturnType, YkDiagnosticCommand.JsonOptions);
        }
    }
    /// <summary>按明确轴号紧急停止，不依赖诊断命令选择或参数编辑状态。</summary>
    public virtual void StopAxis(uint axisIndex)
    {
        lock (_diagnosticGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _client.Axis.StopAxis(axisIndex, YKE_STOP_DEC.YKE_STOP_SEL_EMG);
        }
    }
    private void UpdateConnectionState()
    {
        _controllerConnected = _client.IsControllerConnected;
        _connected = _client.IsConnected;
    }
    private void EnsureOwnedAxesStopped()
    {
        var errors = new List<Exception>();
        if (_client.IsConnected)
        {
            // 先向所有诊断入口启动过的轴尝试停止，状态读取失败不能导致漏发停止。
            foreach (var axis in _movingAxes)
            {
                try
                {
                    StopOwnedAxis(axis);
                }
                catch (Exception error)
                {
                    errors.Add(new InvalidOperationException($"轴 {axis} 停止失败", error));
                }
            }
            foreach (var axis in _movingAxes)
            {
                try
                {
                    var elapsed = Stopwatch.StartNew();
                    while (IsOwnedAxisMoving(axis))
                    {
                        if (elapsed.Elapsed > TimeSpan.FromSeconds(3)) throw new TimeoutException($"轴 {axis} 停止确认超时。");
                        Thread.Sleep(25); // SDK 同步边界内有界回读，仅状态确认后才认为已停止。
                    }
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
            }
        }
        // 停止未确认时保留通道与轴归属；释放失败也不得清除归属，允许调用方重试。
        if (errors.Count > 0) throw new AggregateException("停止确认失败，连接已保留，请重试停止或关闭。", errors);
    }
    /// <summary>平滑停止由诊断入口启动的轴，供无硬件验证替换厂商调用。</summary>
    protected virtual void StopOwnedAxis(uint axis) => _client.Axis.StopAxis(axis, YKE_STOP_DEC.YKE_STOP_SEL_SMOOTH);
    /// <summary>回读诊断入口启动轴的活动状态，仅停止确认后才允许释放连接。</summary>
    protected virtual bool IsOwnedAxisMoving(uint axis) => _client.Axis.ReadAxisStatusBase(axis).active != 0;
    public virtual YkAxisReadback ReadAxis(uint number)
    {
        var state = _client.Axis.ReadAxisStatusBase(number);
        return new(state.power_on == YKE_BOOL.YKE_TRUE, state.is_homed == YKE_BOOL.YKE_TRUE, state.active != 0,
            checked((decimal)_client.Axis.ReadAxisActualPosition(number)), checked((decimal)_client.Axis.ReadAxisActualVelocity(number)),
            state.warnning, (uint)state.axis_warn_id, state.drv_error_id, state.offline == YKE_BOOL.YKE_TRUE,
            state.limit_switch_pos == YKE_BOOL.YKE_TRUE, state.limit_switch_neg == YKE_BOOL.YKE_TRUE,
            state.home_switch == YKE_BOOL.YKE_TRUE, state.soft_emg, state.hard_emg)
        {
            CommandPosition = checked((decimal)_client.Axis.ReadAxisCommandPosition(number)),
            Done = state.done == YKE_BOOL.YKE_TRUE
        };
    }
    public virtual void EnableAxis(uint number, bool enabled)
    {
        if (enabled) _client.Axis.PowerOn(number); else _client.Axis.PowerOff(number);
    }
    public virtual void ClearAxisAlarm(uint number) => _client.Axis.ClearAxisWarn(number);

    /// <summary>合并本次输入与控制器原曲线，只随单次指令传入，不调用设置默认参数接口。</summary>
    private YKS_AxisProfileMotion MergeMotion(uint number, AxisMotionParameters parameters)
    {
        parameters.Validate();
        var motion = _client.Axis.GetAxisProfileMotion(number);
        if (parameters.Velocity is { } velocity) motion.velocity = (double)velocity;
        if (parameters.StartVelocity is { } start) motion.start_velocity = (double)start;
        if (parameters.StopVelocity is { } stop) motion.stop_velocity = (double)stop;
        if (parameters.Acceleration is { } acceleration) motion.acceleration = (double)acceleration;
        if (parameters.Deceleration is { } deceleration) motion.deceleration = (double)deceleration;
        if (parameters.AccelerationJerk is { } accJerk) motion.jerk_acc = (double)accJerk;
        if (parameters.DecelerationJerk is { } decJerk) motion.jerk_dec = (double)decJerk;
        return motion;
    }

    public virtual void Home(uint number, AxisHomeParameters parameters)
    {
        parameters.Validate();
        var config = _client.Axis.GetHomeConfig(number);
        if (parameters.Mode is { } mode)
        {
            if (!Enum.IsDefined((YKE_HOME_MODE)mode)) throw new ArgumentException("控制器不支持此回原模式。");
            config.mode = (YKE_HOME_MODE)mode;
        }
        if (parameters.SearchVelocity is { } search) config.vel_high = (double)search;
        if (parameters.CrawlVelocity is { } crawl) config.vel_low = (double)crawl;
        if (parameters.Acceleration is { } acc) config.acceleration = (double)acc;
        if (parameters.Jerk is { } jerk) config.jerk = (double)jerk;
        if (parameters.Offset is { } offset) config.offset = (double)offset;
        // 清逻辑坐标不修改 clear_encoder；空值保留原控制器处理方式。
        if (parameters.ClearPositionAfterHome is { } clear)
        {
            config.keep_position = clear ? YKE_BOOL.YKE_FALSE : YKE_BOOL.YKE_TRUE;
            if (clear) config.logic_position = 0;
        }
        _client.Axis.StartHome(number, config);
    }
    public virtual void MoveAbsolute(uint number, decimal position, AxisMotionParameters parameters)
        => _client.Axis.MoveAbsoluteEx(number, new() { position = (double)position, motion = MergeMotion(number, parameters), res = new double[4] });
    public virtual void MoveRelative(uint number, decimal distance, AxisMotionParameters parameters)
        => _client.Axis.MoveRelativeEx(number, new() { distance = (double)distance, motion = MergeMotion(number, parameters), res = new double[4] });
    public virtual void MoveVelocity(uint number, bool negative, AxisMotionParameters parameters)
        => _client.Axis.MoveVelocityEx(number, new() { direction = negative ? YKE_DIRECTION.YKE_DIRECTION_NEGATIVE : YKE_DIRECTION.YKE_DIRECTION_POSITIVE, motion = MergeMotion(number, parameters), res = new double[4] });

    public virtual void Home(uint number) => _client.Axis.StartHome(number, _client.Axis.GetHomeConfig(number));
    public virtual void MoveAbsolute(uint number, decimal position, decimal velocity)
    {
        // 沿用现场曲线，只替换本次输入速度，不持久化修改控制器运动参数。
        var motion = _client.Axis.GetAxisProfileMotion(number); motion.velocity = (double)velocity;
        _client.Axis.MoveAbsoluteEx(number, new() { position = (double)position, motion = motion, res = new double[4] });
    }
    public virtual void MoveRelative(uint number, decimal distance, decimal velocity)
    {
        var motion = _client.Axis.GetAxisProfileMotion(number); motion.velocity = (double)velocity;
        _client.Axis.MoveRelativeEx(number, new() { distance = (double)distance, motion = motion, res = new double[4] });
    }
    public virtual void MoveVelocity(uint number, decimal velocity)
        => _client.Axis.MoveVelocity(number, (double)Math.Abs(velocity), velocity > 0 ? YKE_DIRECTION.YKE_DIRECTION_POSITIVE : YKE_DIRECTION.YKE_DIRECTION_NEGATIVE);
    public virtual void Stop(uint number, bool emergency)
        => _client.Axis.StopAxis(number, emergency ? YKE_STOP_DEC.YKE_STOP_SEL_EMG : YKE_STOP_DEC.YKE_STOP_SEL_SMOOTH);
    /// <summary>把板卡内地址解析为 Runtime 全局字节；同一连接固定映射，断开后重新回读。</summary>
    public virtual uint ResolveIoByte(YkIoAddress address, bool output)
    {
        _ioLocations ??= ReadIoLocations();
        return YkIoAddress.ResolveRuntimeByte(_ioLocations, address, output);
    }
    private IReadOnlyList<YkIoByteLocation> ReadIoLocations()
    {
        var result = new List<YkIoByteLocation>();
        // Runtime 可为各卡设置稀疏的全局起始字节；组数量不能当作最高地址，须扫描 SDK 支持的完整范围。
        foreach (var output in new[] { false, true })
        {
            var count = output ? (uint)YKE_SYSTEM_DEFINE.YKE_DIGITAL_OUTPUT_NUM / 8 : DigitalByteCapacity;
            for (uint index = 0; index < count; index++)
            {
                var location = ReadIoLocation(index, output);
                if (location is not null) result.Add(location);
            }
        }
        return result;
    }
    /// <summary>仅读取 SDK 物理归属；未映射字节返回 null，通信错误继续向上传播。</summary>
    protected virtual YkIoByteLocation? ReadIoLocation(uint index, bool output)
    {
        var location = output ? _client.Io.ReadOutputLocation(index) : _client.Io.ReadInputLocation(index);
        return location.valid == YKE_BOOL.YKE_TRUE
            ? new(index, output, (int)location.master, (int)location.type, location.index1, location.index2) : null;
    }
    public virtual bool ReadInput(uint byteIndex, uint bitOffset) => _client.Io.ReadInputBit(byteIndex, bitOffset);
    public virtual bool ReadOutput(uint byteIndex, uint bitOffset) => _client.Io.ReadOutputBit(byteIndex, bitOffset);
    public virtual void WriteOutput(uint byteIndex, uint bitOffset, bool value) => _client.Io.WriteOutputBit(byteIndex, bitOffset, value);
    public virtual void Dispose()
    {
        lock (_diagnosticGate)
        {
            if (_disposed) return;
            Disconnect();
            _client.Dispose();
            _disposed = true;
            _connected = _controllerConnected = false;
        }
    }
}
