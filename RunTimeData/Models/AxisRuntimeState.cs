namespace RunTimeData.Models;

public sealed record AxisRuntimeState
{
    /// <summary>连接时绑定的控制器身份；旧驱动未提供时为空。</summary>
    public string ControllerId { get; init; } = string.Empty;
    /// <summary>实际绑定的物理轴号；用于拒绝配置修改后与旧连接的错误匹配。</summary>
    public int? AxisNo { get; init; }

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

    /// <summary>控制器真实规划位置；不支持独立回读时为 null，不能用实际位置代替。</summary>
    public decimal? CommandPosition { get; init; }

    /// <summary>驱动器报警码；null 表示未提供，零表示已确认无驱动器报警。</summary>
    public uint? DriveAlarmCode { get; init; }
    /// <summary>驱动器报警标志，独立于报警码；部分控制器报警时尚未提供具体码。</summary>
    public bool? DriveAlarmActive { get; init; }

    /// <summary>控制器确认本次指令完成；不支持时为 null。</summary>
    public bool? IsMotionDone { get; init; }

    public decimal Velocity { get; init; }

    public int AlarmCode { get; init; }

    public string AlarmMessage { get; init; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.UtcNow;
}
