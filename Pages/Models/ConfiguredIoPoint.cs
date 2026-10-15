using BasicConfig.Models;
using RunTimeData.Models;

namespace Pages.Models;

/// <summary>配置元数据与同方向、同编号的控制卡回读状态，用于 IO 页面显示。</summary>
public sealed record ConfiguredIoPoint
{
    public required IoPointConfiguration Configuration { get; init; }
    public string PointId => Configuration.Id;
    public DigitalIoDirection Direction { get; init; }
    /// <summary>保留控制卡实际返回的编号，避免写出时改变驱动的地址格式。</summary>
    public string? RuntimePointId { get; init; }
    public bool IsMapped => RuntimePointId is not null;
    /// <summary>经过反向配置处理的逻辑值；没有可靠回读时为 null，不能显示成 OFF。</summary>
    public bool? Value { get; init; }
}
