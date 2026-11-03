using Motion.Models;
using RunTimeData.Models;

namespace Motion.Abstractions;

/// <summary>统一控制卡操作入口；子类仅实现 SDK 调用、状态映射及句柄释放。</summary>
public abstract class MotionControllerBase : IMotionController
{
    private bool _disposed;
    public abstract string ControllerName { get; }
    public abstract MotionConnectionState ConnectionState { get; }
    protected abstract bool EmergencyStopActive { get; }

    private void Validate(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        token.ThrowIfCancellationRequested();
    }

    private Task<MotionOperationResult> AxisOperation(string axisId, Func<Task<MotionOperationResult>> operation, CancellationToken token, bool motion)
    {
        Validate(token);
        if (string.IsNullOrWhiteSpace(axisId)) return Task.FromResult(MotionOperationResult.Failed("轴编号不能为空", axisId));
        if (ConnectionState != MotionConnectionState.Connected) return Task.FromResult(MotionOperationResult.Failed("运动控制器未连接", axisId));
        if (motion && EmergencyStopActive) return Task.FromResult(MotionOperationResult.Failed("急停未解除", axisId));
        return operation();
    }

    public Task<MotionOperationResult> ConnectAsync(CancellationToken cancellationToken = default)
    {
        Validate(cancellationToken);
        return ConnectCoreAsync(cancellationToken);
    }
    protected abstract Task<MotionOperationResult> ConnectCoreAsync(CancellationToken cancellationToken);

    public Task<MotionOperationResult> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        Validate(cancellationToken);
        return DisconnectCoreAsync(cancellationToken);
    }
    protected abstract Task<MotionOperationResult> DisconnectCoreAsync(CancellationToken cancellationToken);

    public Task<MotionOperationResult> EnableAxisAsync(string axisId, bool enabled, CancellationToken cancellationToken = default)
    {
        return AxisOperation(axisId, () => EnableAxisCoreAsync(axisId, enabled, cancellationToken), cancellationToken, enabled);
    }
    protected abstract Task<MotionOperationResult> EnableAxisCoreAsync(string axisId, bool enabled, CancellationToken cancellationToken);

    public Task<MotionOperationResult> HomeAsync(string axisId, CancellationToken cancellationToken = default)
    {
        return AxisOperation(axisId, () => HomeCoreAsync(axisId, cancellationToken), cancellationToken, true);
    }
    protected abstract Task<MotionOperationResult> HomeCoreAsync(string axisId, CancellationToken cancellationToken);

    public Task<MotionOperationResult> MoveAbsoluteAsync(string axisId, decimal position, decimal velocity, CancellationToken cancellationToken = default)
    {
        return AxisOperation(axisId, () => MoveAbsoluteCoreAsync(axisId, position, velocity, cancellationToken), cancellationToken, true);
    }
    protected abstract Task<MotionOperationResult> MoveAbsoluteCoreAsync(string axisId, decimal position, decimal velocity, CancellationToken cancellationToken);

    public Task<MotionOperationResult> MoveRelativeAsync(string axisId, decimal distance, decimal velocity, CancellationToken cancellationToken = default)
    {
        return AxisOperation(axisId, () => MoveRelativeCoreAsync(axisId, distance, velocity, cancellationToken), cancellationToken, true);
    }
    protected abstract Task<MotionOperationResult> MoveRelativeCoreAsync(string axisId, decimal distance, decimal velocity, CancellationToken cancellationToken);

    /// <summary>速度运动沿用连接、急停、取消和资源生命周期检查；速度符号表示方向。</summary>
    public Task<MotionOperationResult> MoveVelocityAsync(string axisId, decimal velocity, CancellationToken cancellationToken = default)
        => AxisOperation(axisId, () => velocity == 0
            ? Task.FromResult(MotionOperationResult.Failed("速度运动速度不能为零", axisId))
            : MoveVelocityCoreAsync(axisId, velocity, cancellationToken), cancellationToken, true);

    protected virtual Task<MotionOperationResult> MoveVelocityCoreAsync(string axisId, decimal velocity, CancellationToken cancellationToken)
        => Task.FromResult(MotionOperationResult.Failed("控制器不支持速度运动", axisId));

    public Task<MotionOperationResult> ExecuteAxisMotionAsync(AxisManualMotionRequest request, CancellationToken cancellationToken = default)
    {
        request.Validate();
        return AxisOperation(request.AxisId, () => ExecuteAxisMotionCoreAsync(request, cancellationToken), cancellationToken, true);
    }
    protected virtual Task<MotionOperationResult> ExecuteAxisMotionCoreAsync(AxisManualMotionRequest request, CancellationToken token)
        => Task.FromResult(MotionOperationResult.Failed("控制器不支持带参数的手动运动", request.AxisId));
    public Task<MotionOperationResult> ClearAxisAlarmAsync(string axisId, CancellationToken cancellationToken = default)
        => AxisOperation(axisId, () => ClearAxisAlarmCoreAsync(axisId, cancellationToken), cancellationToken, false);
    protected virtual Task<MotionOperationResult> ClearAxisAlarmCoreAsync(string axisId, CancellationToken token)
        => Task.FromResult(MotionOperationResult.Failed("控制器不支持清除轴报警", axisId));

    public Task<MotionOperationResult> StopAsync(string axisId, CancellationToken cancellationToken = default)
    {
        return AxisOperation(axisId, () => StopCoreAsync(axisId, cancellationToken), cancellationToken, false);
    }
    protected abstract Task<MotionOperationResult> StopCoreAsync(string axisId, CancellationToken cancellationToken);

    public Task<MotionOperationResult> EmergencyStopAsync(CancellationToken cancellationToken = default)
    {
        Validate(cancellationToken);
        return EmergencyStopCoreAsync(cancellationToken);
    }
    protected abstract Task<MotionOperationResult> EmergencyStopCoreAsync(CancellationToken cancellationToken);

    public Task<MotionRuntimeSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default)
    {
        Validate(cancellationToken);
        return ReadSnapshotCoreAsync(cancellationToken);
    }
    protected abstract Task<MotionRuntimeSnapshot> ReadSnapshotCoreAsync(CancellationToken cancellationToken);
    public Task<DigitalIoSnapshot> ReadDigitalIoAsync(CancellationToken cancellationToken = default)
    {
        Validate(cancellationToken);
        return ReadDigitalIoCoreAsync(cancellationToken);
    }
    protected virtual Task<DigitalIoSnapshot> ReadDigitalIoCoreAsync(CancellationToken cancellationToken)
        => Task.FromResult(new DigitalIoSnapshot());
    public Task<MotionOperationResult> WriteDigitalOutputAsync(string pointId, bool value, CancellationToken cancellationToken = default)
    {
        Validate(cancellationToken);
        if (ConnectionState != MotionConnectionState.Connected || EmergencyStopActive)
            return Task.FromResult(MotionOperationResult.Failed("未连接或急停未解除，禁止写入输出"));
        return WriteDigitalOutputCoreAsync(pointId, value, cancellationToken);
    }
    protected virtual Task<MotionOperationResult> WriteDigitalOutputCoreAsync(string pointId, bool value, CancellationToken cancellationToken)
        => Task.FromResult(MotionOperationResult.Failed("控制器不支持数字 IO"));

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        // 断开失败仍释放 SDK 资源，两个阶段的错误均向调用方报告。
        var errors = new List<Exception>();
        try
        {
            var result = await DisconnectCoreAsync(CancellationToken.None).ConfigureAwait(false);
            if (!result.Success) errors.Add(new InvalidOperationException(result.Message));
        }
        catch (Exception ex) { errors.Add(ex); }
        try { await DisposeResourcesCoreAsync().ConfigureAwait(false); }
        catch (Exception ex) { errors.Add(ex); }
        if (errors.Count > 0) throw new AggregateException("控制器资源释放失败", errors);
        GC.SuppressFinalize(this);
    }
    protected abstract ValueTask DisposeResourcesCoreAsync();
}
