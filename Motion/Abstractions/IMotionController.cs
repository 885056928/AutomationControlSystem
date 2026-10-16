using Motion.Models;
using RunTimeData.Models;

namespace Motion.Abstractions;

public interface IMotionController : IAsyncDisposable
{
    string ControllerName => GetType().Name;

    // 既有轴控制器可继续工作；默认 IO 能力明确标识为不支持。
    Task<DigitalIoSnapshot> ReadDigitalIoAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new DigitalIoSnapshot());
    Task<MotionOperationResult> WriteDigitalOutputAsync(string pointId, bool value, CancellationToken cancellationToken = default)
        => Task.FromResult(MotionOperationResult.Failed("控制器不支持数字 IO"));

    MotionConnectionState ConnectionState { get; }

    Task<MotionOperationResult> ConnectAsync(CancellationToken cancellationToken = default);

    Task<MotionOperationResult> DisconnectAsync(CancellationToken cancellationToken = default);

    Task<MotionOperationResult> EnableAxisAsync(
        string axisId,
        bool enabled,
        CancellationToken cancellationToken = default);

    Task<MotionOperationResult> HomeAsync(
        string axisId,
        CancellationToken cancellationToken = default);

    Task<MotionOperationResult> MoveAbsoluteAsync(
        string axisId,
        decimal position,
        decimal velocity,
        CancellationToken cancellationToken = default);

    Task<MotionOperationResult> MoveRelativeAsync(
        string axisId,
        decimal distance,
        decimal velocity,
        CancellationToken cancellationToken = default);

    /// <summary>按带符号速度持续运动，正负号代表方向；既有驱动默认明确返回不支持。</summary>
    Task<MotionOperationResult> MoveVelocityAsync(string axisId, decimal velocity, CancellationToken cancellationToken = default)
        => Task.FromResult(MotionOperationResult.Failed("控制器不支持速度运动", axisId));

    Task<MotionOperationResult> StopAsync(
        string axisId,
        CancellationToken cancellationToken = default);

    Task<MotionOperationResult> EmergencyStopAsync(CancellationToken cancellationToken = default);

    Task<MotionRuntimeSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default);
}