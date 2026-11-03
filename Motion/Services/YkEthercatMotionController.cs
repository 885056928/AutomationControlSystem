using System.Diagnostics;
using Hardware.Controllers;
using Motion.Abstractions;
using Motion.Models;
using RunTimeData.Models;

namespace Motion.Services;

/// <summary>优易控本机 Runtime 控制器；轴编号和 IO 字节地址由已校验配置显式传入。</summary>
public sealed class YkEthercatMotionController : MotionControllerBase
{
    private readonly YkEthercatHardware _device;
    private readonly Dictionary<string, uint> _axes;
    private readonly YkIoPointBinding[] _io;
    private readonly HashSet<uint> _ownedMotionAxes = [];
    private readonly object _ownershipGate = new();
    private readonly object _commandGate = new();
    private MotionConnectionState _state;
    private volatile bool _emergency;
    public override string ControllerName => "YK_Ethercat";
    public override MotionConnectionState ConnectionState => _state;
    protected override bool EmergencyStopActive => _emergency;
    public YkEthercatMotionController(IReadOnlyDictionary<string, uint> axes,
        IReadOnlyList<YkIoPointBinding> io, YkEthercatHardware? device = null)
    {
        if (axes.Any(item => string.IsNullOrWhiteSpace(item.Key) || item.Value >= YkEthercatHardware.AxisCapacity)
            || axes.Values.Distinct().Count() != axes.Count) throw new ArgumentException("优易控轴编号无效或重复。");
        if (io.Any(point => string.IsNullOrWhiteSpace(point.PointId) || !Enum.IsDefined(point.Direction)
            || point.Address.BoardNo < 0 || point.Address.ByteIndex >= YkEthercatHardware.DigitalByteCapacity || point.Address.BitOffset >= 8)
            || io.Select(point => (point.Direction, point.PointId.ToUpperInvariant())).Distinct().Count() != io.Count)
            throw new ArgumentException("优易控 IO 地址无效或重复。");
        _axes = new(axes, StringComparer.OrdinalIgnoreCase); _io = io.ToArray(); _device = device ?? new();
    }
    // 厂商 SDK 只有同步调用且可能阻塞。仅在此边界转至线程池，客户端仍串行每次 SDK 调用；
    // 取消只能阻止未开始的调用，退出必须等待已进入 SDK 的任务完成后再释放句柄。
    private static Task<T> CallAsync<T>(Func<T> operation, CancellationToken token) => Task.Run(() => { token.ThrowIfCancellationRequested(); return operation(); }, token);
    protected override async Task<MotionOperationResult> ConnectCoreAsync(CancellationToken token)
    {
        if (_device.IsConnected) return MotionOperationResult.Ok("优易控 Runtime 已连接");
        _state = MotionConnectionState.Connecting;
        try
        {
            await CallAsync(() => { _device.ConnectLocal(); return true; }, token).ConfigureAwait(false);
            _state = MotionConnectionState.Connected;
            return MotionOperationResult.Ok("优易控本机 Runtime 已连接");
        }
        catch (Exception error)
        {
            _state = MotionConnectionState.Fault;
            try { await CallAsync(() => { _device.Disconnect(); return true; }, CancellationToken.None).ConfigureAwait(false); }
            catch (Exception cleanup) { throw new AggregateException("优易控连接及回收失败", error, cleanup); }
            throw;
        }
    }
    protected override async Task<MotionOperationResult> DisconnectCoreAsync(CancellationToken token)
    {
        var errors = new List<Exception>();
        if (_device.IsConnected)
        {
            // 只停止本次连接中由本程序发起运动的轴；单轴失败仍尝试其他轴和连接回收。
            uint[] owned; lock (_ownershipGate) owned = _ownedMotionAxes.ToArray();
            // 先向全部归属轴尝试停止，再等待状态确认；回读失败不能成为漏发停止的理由。
            foreach (var number in owned)
            {
                try { await CallAsync(() => { _device.Stop(number, false); return true; }, token).ConfigureAwait(false); }
                catch (Exception error) { errors.Add(new InvalidOperationException($"轴 {number} 退出停止失败", error)); }
            }
            foreach (var number in owned)
            {
                try
                {
                    var deadline = Stopwatch.StartNew();
                    while ((await CallAsync(() => _device.ReadAxis(number), token).ConfigureAwait(false)).Moving)
                    {
                        if (deadline.Elapsed > TimeSpan.FromSeconds(3)) throw new TimeoutException($"轴 {number} 停止确认超时。");
                        await Task.Delay(25, token).ConfigureAwait(false); // 有界回读等待，不以延时视为停止成功。
                    }
                }
                catch (Exception error) { errors.Add(new InvalidOperationException($"轴 {number} 停止确认失败", error)); }
            }
            try
            {
                await CallAsync(() => { _device.Disconnect(); return true; }, token).ConfigureAwait(false);
                lock (_ownershipGate) _ownedMotionAxes.Clear();
            }
            catch (Exception error) { errors.Add(error); }
        }
        _state = errors.Count == 0 ? MotionConnectionState.Disconnected : MotionConnectionState.Fault;
        if (errors.Count > 0) throw new AggregateException("优易控停止或断开失败", errors);
        return MotionOperationResult.Ok("优易控 Runtime 已断开");
    }
    private Task<MotionOperationResult> AxisCallAsync(string id, Action<uint> action, CancellationToken token, bool requireEnabled = false, bool allowDuringEmergency = false)
    {
        if (!_axes.TryGetValue(id, out var number)) return Task.FromResult(MotionOperationResult.Failed("未配置该轴", id));
        return CallAsync(() =>
        {
            // 急停先保持，再等待已进入的指令结束并停止；排队指令须在同一锁内重新检查。
            lock (_commandGate)
            {
                token.ThrowIfCancellationRequested();
                if (_emergency && !allowDuringEmergency) return MotionOperationResult.Failed("急停未解除", id);
                if (requireEnabled)
                {
                    var state = _device.ReadAxis(number);
                    if (!state.Enabled || state.Warning != 0 || state.AxisError != 0 || state.DriveError != 0 || state.Offline || state.SoftEmergency != 0 || state.HardEmergency != 0)
                        return MotionOperationResult.Failed("轴未使能、报警、掉线或急停，禁止运动", id);
                }
                action(number);
                if (requireEnabled) lock (_ownershipGate) _ownedMotionAxes.Add(number);
                return MotionOperationResult.Ok("优易控指令已接受，状态以实际回读为准", id);
            }
        }, token);
    }
    protected override Task<MotionOperationResult> EnableAxisCoreAsync(string id, bool enabled, CancellationToken token)
        => AxisCallAsync(id, number => _device.EnableAxis(number, enabled), token, allowDuringEmergency: !enabled);
    protected override Task<MotionOperationResult> HomeCoreAsync(string id, CancellationToken token)
        => AxisCallAsync(id, _device.Home, token, true);
    protected override Task<MotionOperationResult> MoveAbsoluteCoreAsync(string id, decimal position, decimal velocity, CancellationToken token)
        => velocity <= 0 ? Task.FromResult(MotionOperationResult.Failed("速度必须大于零", id)) : AxisCallAsync(id, number => _device.MoveAbsolute(number, position, velocity), token, true);
    protected override Task<MotionOperationResult> MoveRelativeCoreAsync(string id, decimal distance, decimal velocity, CancellationToken token)
        => velocity <= 0 ? Task.FromResult(MotionOperationResult.Failed("速度必须大于零", id)) : AxisCallAsync(id, number => _device.MoveRelative(number, distance, velocity), token, true);
    protected override Task<MotionOperationResult> MoveVelocityCoreAsync(string id, decimal velocity, CancellationToken token)
        => AxisCallAsync(id, number => _device.MoveVelocity(number, velocity), token, true);
    protected override Task<MotionOperationResult> ClearAxisAlarmCoreAsync(string id, CancellationToken token)
        => AxisCallAsync(id, _device.ClearAxisAlarm, token);
    protected override Task<MotionOperationResult> ExecuteAxisMotionCoreAsync(AxisManualMotionRequest request, CancellationToken token)
    {
        return AxisCallAsync(request.AxisId, number =>
        {
            switch (request.Mode)
            {
                case AxisManualMotionMode.Home: _device.Home(number, request.Home ?? new()); break;
                case AxisManualMotionMode.Relative: _device.MoveRelative(number, request.Position, request.Motion ?? new()); break;
                case AxisManualMotionMode.Absolute: _device.MoveAbsolute(number, request.Position, request.Motion ?? new()); break;
                case AxisManualMotionMode.Jog: _device.MoveVelocity(number, request.Negative, request.Motion ?? new()); break;
                default: throw new ArgumentOutOfRangeException(nameof(request));
            }
        }, token, true);
    }
    protected override Task<MotionOperationResult> StopCoreAsync(string id, CancellationToken token)
        => AxisCallAsync(id, number => _device.Stop(number, false), token, allowDuringEmergency: true);
    protected override async Task<MotionOperationResult> EmergencyStopCoreAsync(CancellationToken token)
    {
        _emergency = true;
        var errors = new List<Exception>();
        foreach (var number in _axes.Values)
        {
            try { await CallAsync(() => { lock (_commandGate) _device.Stop(number, true); return true; }, token).ConfigureAwait(false); }
            catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count > 0) throw new AggregateException("优易控紧急停止失败", errors);
        return MotionOperationResult.Ok("已向所有配置轴发送紧急停止，软件急停保持");
    }
    protected override Task<MotionRuntimeSnapshot> ReadSnapshotCoreAsync(CancellationToken token)
    {
        if (_state != MotionConnectionState.Connected) return Task.FromResult(MotionRuntimeSnapshot.Empty with { ConnectionState = _state });
        return CallAsync(() =>
        {
            var axes = new List<AxisRuntimeState>(); var emergency = _emergency;
            foreach (var item in _axes)
            {
                var value = _device.ReadAxis(item.Value);
                emergency |= value.SoftEmergency != 0 || value.HardEmergency != 0;
                var alarm = value.Warning != 0 || value.AxisError != 0 || value.DriveError != 0 || value.Offline;
                axes.Add(new() { AxisNo = checked((int)item.Value), AxisId = item.Key, DisplayName = item.Key, IsEnabled = value.Enabled, IsHomed = value.Homed,
                    IsMoving = value.Moving, Position = value.Position, Velocity = value.Velocity,
                    CommandPosition = value.CommandPosition, DriveAlarmCode = value.DriveError, DriveAlarmActive = (value.Warning & 2) != 0 || value.DriveError != 0, IsMotionDone = value.Done,
                    PositiveLimit = value.PositiveLimit, NegativeLimit = value.NegativeLimit, OriginSignal = value.OriginSignal,
                    AlarmCode = value.AxisError != 0 ? unchecked((int)value.AxisError) : value.DriveError != 0 ? unchecked((int)value.DriveError) : alarm ? 1 : 0,
                    AlarmMessage = alarm ? $"Axis={value.AxisError}; Drive={value.DriveError}; Warning={value.Warning}; Offline={value.Offline}" : string.Empty });
            }
            if (emergency) _emergency = true; // 旧回读不能清掉随后到达的软件急停保持。
            return new MotionRuntimeSnapshot { ConnectionState = _state, Axes = axes, EmergencyStopActive = emergency,
                IsRunning = axes.Any(axis => axis.IsMoving), StatusMessage = "优易控实际状态回读" };
        }, token);
    }
    protected override Task<DigitalIoSnapshot> ReadDigitalIoCoreAsync(CancellationToken token)
    {
        if (_state != MotionConnectionState.Connected) return Task.FromResult(new DigitalIoSnapshot { IsSupported = true });
        return CallAsync(() => new DigitalIoSnapshot { IsSupported = true, Points = _io.Select(point => new DigitalIoRuntimeState
        {
            PointId = point.PointId, Direction = point.Direction, DisplayName = point.PointId,
            Value = point.Direction == DigitalIoDirection.Input ? _device.ReadInput(_device.ResolveIoByte(point.Address, false), point.Address.BitOffset) : _device.ReadOutput(_device.ResolveIoByte(point.Address, true), point.Address.BitOffset)
        }).ToArray() }, token);
    }
    protected override Task<MotionOperationResult> WriteDigitalOutputCoreAsync(string id, bool value, CancellationToken token)
    {
        var match = _io.Where(point => point.Direction == DigitalIoDirection.Output && string.Equals(point.PointId, id, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (match.Length != 1) return Task.FromResult(MotionOperationResult.Failed("未配置可写输出"));
        var point = match[0];
        return CallAsync(() =>
        {
            lock (_commandGate)
            {
                if (_emergency) return MotionOperationResult.Failed("急停未解除，禁止写入输出");
                _device.WriteOutput(_device.ResolveIoByte(point.Address, true), point.Address.BitOffset, value);
                return MotionOperationResult.Ok("优易控输出指令已接受，状态以回读为准");
            }
        }, token);
    }
    protected override async ValueTask DisposeResourcesCoreAsync()
    {
        await CallAsync(() => { _device.Dispose(); return true; }, CancellationToken.None).ConfigureAwait(false);
        _state = MotionConnectionState.Disconnected;
    }
}
