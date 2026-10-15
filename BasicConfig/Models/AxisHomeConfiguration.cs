using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>单轴回原参数，null 表示未配置；速度、加速度和偏移单位沿用轴现场标定。</summary>
public sealed class AxisHomeConfiguration
{
    /// <summary>回原模式编号，按所用驱动的模式定义配置，不自动选择模式；null 表示未配置。</summary>
    [JsonPropertyName("Mode")]
    public int? Mode { get; set; }

    /// <summary>搜索速度，配置后须大于零；null 表示未配置。</summary>
    [JsonPropertyName("SearchVelocity")]
    public decimal? SearchVelocity { get; set; }

    /// <summary>爬行速度，配置后须大于零；null 表示未配置。</summary>
    [JsonPropertyName("CrawlVelocity")]
    public decimal? CrawlVelocity { get; set; }

    /// <summary>回原加速度，配置后须大于零；null 表示未配置。</summary>
    [JsonPropertyName("Acceleration")]
    public decimal? Acceleration { get; set; }

    /// <summary>回原变加速度，零值及正负含义由驱动和速度曲线定义；null 表示未配置。</summary>
    [JsonPropertyName("Jerk")]
    public decimal? Jerk { get; set; }

    /// <summary>回原偏移，允许正负及零，不等同于强制清零坐标；null 表示未配置。</summary>
    [JsonPropertyName("Offset")]
    public decimal? Offset { get; set; }

    /// <summary>回原后是否清除逻辑坐标；不是驱动器编码器清零指令；null 表示未配置。</summary>
    [JsonPropertyName("ClearPositionAfterHome")]
    public bool? ClearPositionAfterHome { get; set; }

}
