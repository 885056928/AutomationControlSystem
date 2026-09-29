using Motion.Abstractions;
using Motion.Models;
using RunTimeData.Models;

namespace Motion.Services;

public sealed class SimulationMotionController : IMotionController
{
    private readonly object _syncRoot = new();
    private readonly Dictionary<string, AxisRuntimeState> _axes;
    private MotionConnectionState _connectionState = MotionConnectionState.Disconnected;
    private bool _emergencyStopActive;
    private bool _disposed;

    public SimulationMotionController(IEnumerable<AxisRuntimeState>? axes = null)
    {
        var initialAxes = axes ?? CreateDefaultAxes();
        _axes = initialAxes.ToDictionary(axis => axis.AxisId, StringComparer.OrdinalIgnoreCase);
    }

    public MotionConnectionState ConnectionState
    {
        get
        {
            lock (_syncRoot)
            {
                return _connectionState;
            }
        }
    }

    public Task<MotionOperationResult> ConnectAsync(CancellationToken cancellationToken = default)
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

    public Task<MotionOperationResult> DisconnectAsync(CancellationToken cancellationToken = default)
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

    public Task<MotionOperationResult> EnableAxisAsync(string axisId, bool enabled, CancellationToken cancellationToken = default)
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

    public Task<MotionOperationResult> HomeAsync(string axisId, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            IsHomed = true,
            Position = 0,
            Velocity = 0,
            IsMoving = false,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "回零完成", cancellationToken);
    }

    public Task<MotionOperationResult> MoveAbsoluteAsync(string axisId, decimal position, decimal velocity, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            Position = position,
            Velocity = velocity,
            IsMoving = false,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "绝对运动完成", cancellationToken);
    }

    public Task<MotionOperationResult> MoveRelativeAsync(string axisId, decimal distance, decimal velocity, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            Position = axis.Position + distance,
            Velocity = velocity,
            IsMoving = false,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "相对运动完成", cancellationToken);
    }

    public Task<MotionOperationResult> StopAsync(string axisId, CancellationToken cancellationToken = default)
    {
        return UpdateAxisAsync(axisId, axis => axis with
        {
            IsMoving = false,
            Velocity = 0,
            UpdatedAt = DateTimeOffset.UtcNow
        }, "轴已停止", cancellationToken, allowDuringEmergency: true);
    }

    public Task<MotionOperationResult> EmergencyStopAsync(CancellationToken cancellationToken = default)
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

    public Task<MotionRuntimeSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default)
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

    public ValueTask DisposeAsync()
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

    private static IReadOnlyList<AxisRuntimeState> CreateDefaultAxes()
    {
        return
        [
            new AxisRuntimeState { AxisId = "X", DisplayName = "X轴" },
            new AxisRuntimeState { AxisId = "Y", DisplayName = "Y轴" },
            new AxisRuntimeState { AxisId = "Z", DisplayName = "Z轴" }
        ];
    }
}