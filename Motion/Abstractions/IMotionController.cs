using Motion.Models;
using RunTimeData.Models;

namespace Motion.Abstractions;

public interface IMotionController : IAsyncDisposable
{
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

    Task<MotionOperationResult> StopAsync(
        string axisId,
        CancellationToken cancellationToken = default);

    Task<MotionOperationResult> EmergencyStopAsync(CancellationToken cancellationToken = default);

    Task<MotionRuntimeSnapshot> ReadSnapshotAsync(CancellationToken cancellationToken = default);
}