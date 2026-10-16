namespace RunTimeData.Models;

public sealed record DigitalIoRuntimeState
{
    /// <summary>连接时绑定的控制器身份，防止配置换卡后仍向旧卡输出。</summary>
    public string ControllerId { get; init; } = string.Empty;
    public string PointId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public DigitalIoDirection Direction { get; init; }
    public bool Value { get; init; }
}
