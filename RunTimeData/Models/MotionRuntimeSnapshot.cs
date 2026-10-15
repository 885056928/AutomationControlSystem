namespace RunTimeData.Models;

public sealed record MotionRuntimeSnapshot
{
    public static MotionRuntimeSnapshot Empty { get; } = new();

    public long Sequence { get; init; }

    public MotionConnectionState ConnectionState { get; init; } = MotionConnectionState.Disconnected;

    public bool EmergencyStopActive { get; init; }

    public bool IsRunning { get; init; }

    public string StatusMessage { get; init; } = string.Empty;

    public IReadOnlyList<AxisRuntimeState> Axes { get; init; } = [];

    public DigitalIoSnapshot DigitalIo { get; init; } = new();

    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
}