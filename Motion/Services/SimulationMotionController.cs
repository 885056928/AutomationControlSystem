using Motion.Abstractions;
using Motion.Models;
using RunTimeData.Models;

namespace Motion.Services;

public sealed class SimulationMotionController : MotionControllerBase
{
    private const decimal DefaultManualVelocity = 100m;
    private readonly object _syncRoot = new();
    private readonly Dictionary<string, AxisRuntimeState> _axes;
    private readonly Dictionary<string, DigitalIoRuntimeState> _io;
    private MotionConnectionState _connectionState = MotionConnectionState.Disconnected;
    private bool _emergencyStopActive;
    private bool _disposed;

    public SimulationMotionController(IEnumerable<AxisRuntimeState>? axes = null, IEnumerable<DigitalIoRuntimeState>? io = null)
    {
        var initialAxes = axes ?? CreateDefaultAxes();
        // 仿真初始化时计划与实际位置一致；真实驱动缺失规划回读时仍保留 null。
        _axes = initialAxes.ToDictionary(axis => axis.AxisId,
            axis => axis with { CommandPosition = axis.CommandPosition ?? axis.Position, IsMotionDone = axis.IsMotionDone ?? !axis.IsMoving }, StringComparer.OrdinalIgnoreCase);
        _io = (io ?? CreateDefaultIo()).ToDictionary(point => point.PointId, StringComparer.OrdinalIgnoreCase);
        if (_axes.Keys.Any(string.IsNullOrWhiteSpace) || _io.Keys.Any(string.IsNullOrWhiteSpace)
            || _io.Values.Any(point => !Enum.IsDefined(point.Direction)))
            throw new ArgumentException("轴和 IO 编号必须有效且唯一");
    }

    public override string ControllerName => "Simulation";
    protected override bool EmergencyStopActive { get { lock (_syncRoot) return _emergencyStopActive; } }

    public override MotionConnectionState ConnectionState
    {
        get
        {
            lock (_syncRoot)
            {
                return _connectionState;
            }
        }
    }

    protected override Task<MotionOperationResult> ConnectCoreAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_syncRoot)
        {
            // 重复连接不能绕过急停；仅新建连接沿用原有初始化行为。
            if (_connectionState != MotionConnectionState.Connected)
            {
                _connectionState = MotionConnectionState.Connected;
                _emergencyStopActive = false;
            }
        }

        return Task.FromResult(MotionOperationResult.Ok("运动控制器已连接"));
    }

    protected override Task<MotionOperationResult> DisconnectCoreAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_syncRoot)
        {
            _connectionState = MotionConnectionState.Disconnected;
            foreach (var axisId in _axes.Keys.ToList())
            {
                _axes[axisId] = _axes[axisId] with { IsMoving = false, UpdatedAt = DateTimeOffset.UtcNow };
            }
        }

        return Task.FromResult(MotionOperationResult.Ok("运动控制器已断开"));
    }

    protected override Task<MotionOperationResult> EnableAxisCoreAsync(string axisId, bool enabled, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            IsEnabled = enabled,
            IsMoving = false,
            AlarmCode = 0,
            AlarmMessage = string.Empty,
            UpdatedAt = DateTimeOffset.UtcNow
        }, enabled ? "轴已使能" : "轴已禁用", cancellationToken, allowDuringEmergency: !enabled);
    }

    protected override Task<MotionOperationResult> HomeCoreAsync(string axisId, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            IsHomed = true,
            OriginSignal = true,
            Position = 0, CommandPosition = 0, IsMotionDone = true,
            Velocity = 0,
            IsMoving = false,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "回零完成", cancellationToken);
    }

    protected override Task<MotionOperationResult> MoveAbsoluteCoreAsync(string axisId, decimal position, decimal velocity, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            Position = position, CommandPosition = position, IsMotionDone = true,
            OriginSignal = axis.OriginSignal.HasValue ? position == 0 : null,
            Velocity = velocity,
            IsMoving = false,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "绝对运动完成", cancellationToken);
    }

    protected override Task<MotionOperationResult> MoveRelativeCoreAsync(string axisId, decimal distance, decimal velocity, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            Position = axis.Position + distance, CommandPosition = axis.Position + distance, IsMotionDone = true,
            OriginSignal = axis.OriginSignal.HasValue ? axis.Position + distance == 0 : null,
            Velocity = velocity,
            IsMoving = false,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "相对运动完成", cancellationToken);
    }

    protected override Task<MotionOperationResult> MoveVelocityCoreAsync(string axisId, decimal velocity, CancellationToken cancellationToken = default)
    {
        // 仿真只返回持续运动状态，不用定时器虚构实时位置；停止由现有停止/急停操作确认。
        return UpdateAxisAsync(axisId, axis => axis with
        {
            Velocity = velocity, IsMoving = true, IsMotionDone = false, UpdatedAt = DateTimeOffset.UtcNow
        }, "速度运动已启动", cancellationToken);
    }

    protected override Task<MotionOperationResult> ClearAxisAlarmCoreAsync(string id, CancellationToken token)
        => UpdateAxisAsync(id, axis => axis with { AlarmCode = 0, AlarmMessage = string.Empty, DriveAlarmCode = 0, DriveAlarmActive = false }, "轴报警已清除", token);

    protected override Task<MotionOperationResult> ExecuteAxisMotionCoreAsync(AxisManualMotionRequest request, CancellationToken token)
    {
        lock (_syncRoot)
        {
            if (!_axes.TryGetValue(request.AxisId, out var axis) || !axis.IsEnabled || axis.AlarmCode != 0 || axis.DriveAlarmCode is > 0 || axis.DriveAlarmActive == true)
                return Task.FromResult(MotionOperationResult.Failed("轴未使能或存在报警", request.AxisId));
        }
        var speed = request.Motion?.Velocity ?? DefaultManualVelocity; // 仿真曲线的默认运行速度，不代表真实控制器配置。
        return request.Mode switch
        {
            AxisManualMotionMode.Home => UpdateAxisAsync(request.AxisId, axis => axis with
            {
                IsHomed = true, OriginSignal = true, IsMoving = false, IsMotionDone = true,
                Position = request.Home?.ClearPositionAfterHome == false ? axis.Position : request.Home?.ClearPositionAfterHome == true ? 0 : request.Home?.Offset ?? 0,
                CommandPosition = request.Home?.ClearPositionAfterHome == false ? axis.CommandPosition : request.Home?.ClearPositionAfterHome == true ? 0 : request.Home?.Offset ?? 0,
                Velocity = 0, UpdatedAt = DateTimeOffset.UtcNow
            }, "仿真回原完成", token),
            AxisManualMotionMode.Relative => MoveRelativeCoreAsync(request.AxisId, request.Position, speed, token),
            AxisManualMotionMode.Absolute => MoveAbsoluteCoreAsync(request.AxisId, request.Position, speed, token),
            AxisManualMotionMode.Jog => MoveVelocityCoreAsync(request.AxisId, request.Negative ? -speed : speed, token),
            _ => throw new ArgumentOutOfRangeException(nameof(request))
        };
    }
    protected override Task<MotionOperationResult> StopCoreAsync(string axisId, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            IsMoving = false,
            IsMotionDone = true,
            Velocity = 0,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "轴已停止", cancellationToken, allowDuringEmergency: true);
    }

    protected override Task<MotionOperationResult> EmergencyStopCoreAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_syncRoot)
        {
            _emergencyStopActive = true;
            foreach (var axisId in _axes.Keys.ToList())
            {
                _axes[axisId] = _axes[axisId] with
                {
                    IsMoving = false,
                    Velocity = 0,
                    UpdatedAt = DateTimeOffset.UtcNow
                };
            }
        }

        return Task.FromResult(MotionOperationResult.Ok("急停已触发"));
    }

    protected override Task<MotionRuntimeSnapshot> ReadSnapshotCoreAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_syncRoot)
        {
            return Task.FromResult(new MotionRuntimeSnapshot
            {
                ConnectionState = _connectionState,
                EmergencyStopActive = _emergencyStopActive,
                IsRunning = _axes.Values.Any(axis => axis.IsMoving),
                StatusMessage = _connectionState == MotionConnectionState.Connected ? "仿真运控在线" : "仿真运控离线",
                Axes = _axes.Values.OrderBy(axis => axis.AxisId, StringComparer.OrdinalIgnoreCase).ToList(),
                UpdatedAt = DateTimeOffset.UtcNow
            });
        }
    }

    protected override ValueTask DisposeResourcesCoreAsync()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return ValueTask.CompletedTask;
            }

            _disposed = true;
            _connectionState = MotionConnectionState.Disconnected;
        }

        return ValueTask.CompletedTask;
    }

    private Task<MotionOperationResult> UpdateAxisAsync(
        string axisId,
        Func<AxisRuntimeState, AxisRuntimeState> update,
        string successMessage,
        CancellationToken cancellationToken,
        bool allowDuringEmergency = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(axisId))
        {
            return Task.FromResult(MotionOperationResult.Failed("轴编号不能为空"));
        }

        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (_connectionState != MotionConnectionState.Connected)
            {
                return Task.FromResult(MotionOperationResult.Failed("运动控制器未连接", axisId));
            }

            if (!_axes.TryGetValue(axisId, out var axis))
            {
                return Task.FromResult(MotionOperationResult.Failed($"未找到轴：{axisId}", axisId));
            }

            // 急停保持期间禁止回零、移动和使能，但仍允许停止和去使能。
            if (_emergencyStopActive && !allowDuringEmergency)
            {
                return Task.FromResult(MotionOperationResult.Failed("急停未解除，禁止轴运动或使能", axisId));
            }

            _axes[axisId] = update(axis);
        }

        return Task.FromResult(MotionOperationResult.Ok(successMessage, axisId));
    }

    protected override Task<DigitalIoSnapshot> ReadDigitalIoCoreAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_syncRoot)
            return Task.FromResult(new DigitalIoSnapshot { IsSupported = true, Points = _io.Values.ToArray() });
    }

    protected override Task<MotionOperationResult> WriteDigitalOutputCoreAsync(string pointId, bool value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_syncRoot)
        {
            if (!_io.TryGetValue(pointId, out var point) || point.Direction != DigitalIoDirection.Output)
                return Task.FromResult(MotionOperationResult.Failed("输出点位不存在或为只读输入"));
            // 与急停使用同一把锁，避免检查后急停发生却继续改变输出。
            if (_emergencyStopActive) return Task.FromResult(MotionOperationResult.Failed("急停未解除"));
            _io[pointId] = point with { Value = value };
            return Task.FromResult(MotionOperationResult.Ok("数字输出已写入"));
        }
    }

    private static IEnumerable<DigitalIoRuntimeState> CreateDefaultIo() =>
        Enumerable.Range(0, 8).SelectMany(index => new[]
        {
            new DigitalIoRuntimeState { PointId = $"DI{index}", DisplayName = $"DI {index}", Direction = DigitalIoDirection.Input },
            new DigitalIoRuntimeState { PointId = $"DO{index}", DisplayName = $"DO {index}", Direction = DigitalIoDirection.Output }
        });

    private static IReadOnlyList<AxisRuntimeState> CreateDefaultAxes()
    {
        return
        [
            new AxisRuntimeState { AxisId = "X", DisplayName = "X轴", CommandPosition = 0, DriveAlarmCode = 0, IsMotionDone = true, PositiveLimit = false, NegativeLimit = false, OriginSignal = false },
            new AxisRuntimeState { AxisId = "Y", DisplayName = "Y轴", CommandPosition = 0, DriveAlarmCode = 0, IsMotionDone = true, PositiveLimit = false, NegativeLimit = false, OriginSignal = false },
            new AxisRuntimeState { AxisId = "Z", DisplayName = "Z轴", CommandPosition = 0, DriveAlarmCode = 0, IsMotionDone = true, PositiveLimit = false, NegativeLimit = false, OriginSignal = false }
        ];
    }
}