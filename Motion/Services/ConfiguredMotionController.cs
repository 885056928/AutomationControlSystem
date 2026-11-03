using Motion.Abstractions;
using Motion.Models;
using RunTimeData.Models;

namespace Motion.Services;

/// <summary>按配置延迟创建所需控制器，统一连接、路由和释放；构造与离线读取不会访问硬件。</summary>
public sealed class ConfiguredMotionController(Func<IReadOnlyList<MotionControllerRegistration>> load) : IMotionController
{
    private IReadOnlyList<MotionControllerRegistration>? _controllers;
    private readonly Dictionary<string, IMotionController> _axes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IMotionController> _outputs = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed, _fault;
    public string ControllerName => _controllers is null ? "Configured" : string.Join(", ", _controllers.Select(item => item.ControllerId));
    public MotionConnectionState ConnectionState => _fault ? MotionConnectionState.Fault
        : _controllers is { Count: > 0 } && _controllers.All(item => item.Controller.ConnectionState == MotionConnectionState.Connected)
            ? MotionConnectionState.Connected : MotionConnectionState.Disconnected;

    public async Task<MotionOperationResult> ConnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); cancellationToken.ThrowIfCancellationRequested();
        if (ConnectionState == MotionConnectionState.Connected) return MotionOperationResult.Ok("所需控制器已连接");
        if (_controllers is null)
        {
            _controllers = load();
            if (_controllers.Select(item => item.ControllerId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _controllers.Count)
                throw new ArgumentException("控制器标识重复。");
            foreach (var item in _controllers)
            {
                foreach (var axis in item.AxisIds) if (!_axes.TryAdd(axis, item.Controller)) throw new ArgumentException($"轴逻辑标识重复：{axis}");
                foreach (var output in item.OutputIds) if (!_outputs.TryAdd(output, item.Controller)) throw new ArgumentException($"输出逻辑标识重复：{output}");
            }
        }
        Exception? failure = null; string? rejected = null;
        try
        {
            foreach (var item in _controllers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.Controller.ConnectionState == MotionConnectionState.Connected) continue;
                var result = await item.Controller.ConnectAsync(cancellationToken).ConfigureAwait(false);
                if (!result.Success) { rejected = $"{item.ControllerId}：{result.Message}"; break; }
            }
        }
        catch (Exception error) { failure = error; }
        if (failure is not null || rejected is not null)
        {
            _fault = true;
            // 回收只尝试一次；保留原始失败和回收失败，不用重复调用掩盖生命周期问题。
            try
            {
                var rollback = await DisconnectAllAsync(CancellationToken.None).ConfigureAwait(false);
                if (!rollback.Success) throw new InvalidOperationException(rollback.Message);
            }
            catch (Exception cleanup) { throw new AggregateException("控制器连接失败且回收失败", failure ?? new InvalidOperationException(rejected), cleanup); }
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            return MotionOperationResult.Failed(rejected!);
        }
        _fault = false;
        return MotionOperationResult.Ok(_controllers.Count == 0 ? "配置中没有需要连接的控制器" : $"所需控制器已连接：{ControllerName}");
    }

    private Task<MotionOperationResult> Route(string id, Dictionary<string, IMotionController> routes, Func<IMotionController, Task<MotionOperationResult>> action)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ConnectionState != MotionConnectionState.Connected) return Task.FromResult(MotionOperationResult.Failed("所需控制器未全部连接", id));
        return routes.TryGetValue(id, out var controller) ? action(controller) : Task.FromResult(MotionOperationResult.Failed($"未配置控制器归属：{id}", id));
    }
    public Task<MotionOperationResult> EnableAxisAsync(string axisId, bool enabled, CancellationToken cancellationToken = default)
        => Route(axisId, _axes, controller => controller.EnableAxisAsync(axisId, enabled, cancellationToken));
    public Task<MotionOperationResult> HomeAsync(string axisId, CancellationToken cancellationToken = default)
        => Route(axisId, _axes, controller => controller.HomeAsync(axisId, cancellationToken));
    public Task<MotionOperationResult> MoveAbsoluteAsync(string axisId, decimal position, decimal velocity, CancellationToken cancellationToken = default)
        => Route(axisId, _axes, controller => controller.MoveAbsoluteAsync(axisId, position, velocity, cancellationToken));
    public Task<MotionOperationResult> MoveRelativeAsync(string axisId, decimal distance, decimal velocity, CancellationToken cancellationToken = default)
        => Route(axisId, _axes, controller => controller.MoveRelativeAsync(axisId, distance, velocity, cancellationToken));
    public Task<MotionOperationResult> MoveVelocityAsync(string axisId, decimal velocity, CancellationToken cancellationToken = default)
        => Route(axisId, _axes, controller => controller.MoveVelocityAsync(axisId, velocity, cancellationToken));
    public Task<MotionOperationResult> ExecuteAxisMotionAsync(AxisManualMotionRequest request, CancellationToken cancellationToken = default)
        => Route(request.AxisId, _axes, controller => controller.ExecuteAxisMotionAsync(request, cancellationToken));
    public Task<MotionOperationResult> ClearAxisAlarmAsync(string axisId, CancellationToken cancellationToken = default)
        => Route(axisId, _axes, controller => controller.ClearAxisAlarmAsync(axisId, cancellationToken));
    public Task<MotionOperationResult> StopAsync(string axisId, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // 部分连接失效时，仍允许对已连接轴停止，不能用整组状态挡住紧急操作。
        return _axes.TryGetValue(axisId, out var controller) ? controller.StopAsync(axisId, cancellationToken)
            : Task.FromResult(MotionOperationResult.Failed($"未配置轴：{axisId}"));
    }
    public Task<MotionOperationResult> WriteDigitalOutputAsync(string pointId, bool value, CancellationToken cancellationToken = default)
        => Route(pointId, _outputs, controller => controller.WriteDigitalOutputAsync(pointId, value, cancellationToken));
    public async Task<MotionRuntimeSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); cancellationToken.ThrowIfCancellationRequested();
        if (ConnectionState != MotionConnectionState.Connected) return MotionRuntimeSnapshot.Empty with { ConnectionState = ConnectionState };
        var snapshots = new List<MotionRuntimeSnapshot>();
        foreach (var item in _controllers!)
        {
            var snapshot = await item.Controller.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
            snapshots.Add(snapshot with { Axes = snapshot.Axes.Select(axis => axis with { ControllerId = item.ControllerId }).ToArray() });
        }
        return new() { ConnectionState = ConnectionState, Axes = snapshots.SelectMany(snapshot => snapshot.Axes).ToArray(),
            EmergencyStopActive = snapshots.Any(snapshot => snapshot.EmergencyStopActive), IsRunning = snapshots.Any(snapshot => snapshot.IsRunning), StatusMessage = ControllerName };
    }
    public async Task<DigitalIoSnapshot> ReadDigitalIoAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this); cancellationToken.ThrowIfCancellationRequested();
        if (ConnectionState != MotionConnectionState.Connected) return new();
        var snapshots = new List<DigitalIoSnapshot>();
        foreach (var item in _controllers!)
        {
            var snapshot = await item.Controller.ReadDigitalIoAsync(cancellationToken).ConfigureAwait(false);
            snapshots.Add(snapshot with { Points = snapshot.Points.Select(point => point with { ControllerId = item.ControllerId }).ToArray() });
        }
        return new() { IsSupported = snapshots.Any(snapshot => snapshot.IsSupported), Points = snapshots.SelectMany(snapshot => snapshot.Points).ToArray() };
    }
    public async Task<MotionOperationResult> EmergencyStopAsync(CancellationToken cancellationToken = default)
        => await BroadcastAsync(controller => controller.EmergencyStopAsync(cancellationToken)).ConfigureAwait(false);
    public async Task<MotionOperationResult> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var result = await DisconnectAllAsync(cancellationToken).ConfigureAwait(false);
        _fault = !result.Success; return result;
    }
    private Task<MotionOperationResult> DisconnectAllAsync(CancellationToken token)
        => BroadcastAsync(controller => controller.DisconnectAsync(token));
    private async Task<MotionOperationResult> BroadcastAsync(Func<IMotionController, Task<MotionOperationResult>> operation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var errors = new List<Exception>(); var rejected = new List<string>();
        // 急停和释放均逐个尝试，前一张卡失败不能阻止后续控制器收尾。
        foreach (var item in _controllers ?? [])
        {
            try { var result = await operation(item.Controller).ConfigureAwait(false); if (!result.Success) rejected.Add($"{item.ControllerId}：{result.Message}"); }
            catch (Exception error) { errors.Add(new InvalidOperationException(item.ControllerId + "：" + error.Message, error)); }
        }
        if (errors.Count > 0) throw new AggregateException("控制器操作失败", errors);
        return rejected.Count > 0 ? MotionOperationResult.Failed(string.Join("; ", rejected)) : MotionOperationResult.Ok("控制器操作已完成");
    }
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        var errors = new List<Exception>();
        foreach (var item in _controllers ?? [])
        {
            try { await item.Controller.DisposeAsync().ConfigureAwait(false); }
            catch (Exception error) { errors.Add(new InvalidOperationException(item.ControllerId + "：" + error.Message, error)); }
        }
        _disposed = true;
        if (errors.Count > 0) throw new AggregateException("控制器资源释放失败", errors);
    }
}
