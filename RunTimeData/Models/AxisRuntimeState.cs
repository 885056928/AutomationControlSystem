namespace RunTimeData.Models;

public sealed record AxisRuntimeState
{
    public string AxisId { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public bool IsEnabled { get; init; }

    public bool IsHomed { get; init; }

    public bool IsMoving { get; init; }

    public decimal Position { get; init; }

    public decimal Velocity { get; init; }

    public int AlarmCode { get; init; }

    public string AlarmMessage { get; init; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
}