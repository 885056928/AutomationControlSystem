namespace Hardware.Models;

/// <summary>优易控原始回读转换为硬件层数据，Motion 无需直接依赖厂商结构体。</summary>
public sealed record YkAxisReadback(bool Enabled, bool Homed, bool Moving, decimal Position, decimal Velocity,
    uint Warning, uint AxisError, uint DriveError, bool Offline, bool PositiveLimit, bool NegativeLimit,
    bool OriginSignal, uint SoftEmergency, uint HardEmergency)
{
    /// <summary>独立回读的规划位置，兼容未提供此字段的硬件实现。</summary>
    public decimal? CommandPosition { get; init; }
    /// <summary>SDK 的指令完成标志。</summary>
    public bool? Done { get; init; }
}
