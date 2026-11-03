using Motion.Abstractions;
using Motion.Models;
using RunTimeData.Services;

namespace Motion.Services;

public sealed class MotionControlManager : IAsyncDisposable
{
    private long _refreshVersion;
    private readonly IMotionController _controller;
    private readonly RuntimeDataStore _runtimeDataStore;

    public MotionControlManager(
        IMotionController controller,
        RuntimeDataStore runtimeDataStore)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _runtimeDataStore = runtimeDataStore ?? throw new ArgumentNullException(nameof(runtimeDataStore));
    }

    public RunTimeData.Models.MotionConnectionState ConnectionState => _controller.ConnectionState;

    public string ControllerName => _controller.ControllerName;

    public RuntimeDataStore RuntimeDataStore => _runtimeDataStore;

    public Task<MotionOperationResult> ConnectAsync(CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.ConnectAsync(cancellationToken),
            cancellationToken);
    }

    public Task<MotionOperationResult> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.DisconnectAsync(cancellationToken),
            cancellationToken);
    }

    public Task<MotionOperationResult> EnableAxisAsync(
        string axisId,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.EnableAxisAsync(axisId, enabled, cancellationToken),
            cancellationToken);
    }

    public Task<MotionOperationResult> HomeAsync(
        string axisId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.HomeAsync(axisId, cancellationToken),
            cancellationToken);
    }

    public Task<MotionOperationResult> MoveAbsoluteAsync(
        string axisId,
        decimal position,
        decimal velocity,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.MoveAbsoluteAsync(axisId, position, velocity, cancellationToken),
            cancellationToken);
    }

    public Task<MotionOperationResult> MoveRelativeAsync(
        string axisId,
        decimal distance,
        decimal velocity,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.MoveRelativeAsync(axisId, distance, velocity, cancellationToken),
            cancellationToken);
    }

    /// <summary>下发持续速度运动后回读，状态只采用驱动确认的结果。</summary>
    public Task<MotionOperationResult> MoveVelocityAsync(string axisId, decimal velocity, CancellationToken cancellationToken = default)
        => ExecuteAndRefreshAsync(() => _controller.MoveVelocityAsync(axisId, velocity, cancellationToken), cancellationToken);

    public Task<MotionOperationResult> ExecuteAxisMotionAsync(AxisManualMotionRequest request, CancellationToken cancellationToken = default)
        => ExecuteAndRefreshAsync(() => _controller.ExecuteAxisMotionAsync(request, cancellationToken), cancellationToken);
    public Task<MotionOperationResult> ClearAxisAlarmAsync(string axisId, CancellationToken cancellationToken = default)
        => ExecuteAndRefreshAsync(() => _controller.ClearAxisAlarmAsync(axisId, cancellationToken), cancellationToken);

    public Task<MotionOperationResult> StopAsync(
        string axisId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.StopAsync(axisId, cancellationToken),
            cancellationToken);
    }

    public Task<MotionOperationResult> EmergencyStopAsync(CancellationToken cancellationToken = default)
    {
        return ExecuteAndRefreshAsync(
            () => _controller.EmergencyStopAsync(cancellationToken),
            cancellationToken);
    }

    public Task<MotionOperationResult> WriteDigitalOutputAsync(string pointId, bool value, CancellationToken cancellationToken = default)
        => ExecuteAndRefreshAsync(() => _controller.WriteDigitalOutputAsync(pointId, value, cancellationToken), cancellationToken);

    public async Task RefreshRuntimeDataAsync(CancellationToken cancellationToken = default)
    {
        var version = Interlocked.Increment(ref _refreshVersion);
        var snapshot = await _controller.ReadSnapshotAsync(cancellationToken).ConfigureAwait(false);
        // 两类状态读取成功后再发布，读取失败不把请求值当作已生效的输出。
        var io = await _controller.ReadDigitalIoAsync(cancellationToken).ConfigureAwait(false);
        // 急停等新回读启动后，旧回读不得覆盖它；原子校验在数据锁内，通知在锁外。
        _runtimeDataStore.TryPublish(snapshot with { DigitalIo = io }, () => Interlocked.Read(ref _refreshVersion) == version);
    }

    public ValueTask DisposeAsync()
    {
        return _controller.DisposeAsync();
    }

    private async Task<MotionOperationResult> ExecuteAndRefreshAsync(
        Func<Task<MotionOperationResult>> operation,
        CancellationToken cancellationToken)
    {
        var result = await operation().ConfigureAwait(false);
        if (result.Success)
        {
            await RefreshRuntimeDataAsync(cancellationToken).ConfigureAwait(false);
        }

        return result;
    }
}