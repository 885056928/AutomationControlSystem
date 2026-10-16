namespace RunTimeData.Models;

public sealed record AxisRuntimeState
{
    public string AxisId { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public bool IsEnabled { get; init; }

    public bool IsHomed { get; init; }

    public bool IsMoving { get; init; }

    /// <summary>正限位信号；控制器未提供此能力时为 null，不能当作未触发。</summary>
    public bool? PositiveLimit { get; init; }

    /// <summary>负限位信号；控制器未提供此能力时为 null。</summary>
    public bool? NegativeLimit { get; init; }

    /// <summary>原点传感器信号，与回零完成状态分别表示；未提供时为 null。</summary>
    public bool? OriginSignal { get; init; }

    public decimal Position { get; init; }

    public decimal Velocity { get; init; }

    public int AlarmCode { get; init; }

    public string AlarmMessage { get; init; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
}