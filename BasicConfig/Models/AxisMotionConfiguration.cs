using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>单轴运动曲线公共参数，供相对、绝对和速度运动独立保存；null 表示未配置，单位沿用轴现场标定，不自动下发设备。</summary>
public class AxisMotionConfiguration
{
    /// <summary>运行速度，配置后必须大于零；null 表示未配置。</summary>
    [JsonPropertyName("Velocity")]
    public decimal? Velocity { get; set; }

    /// <summary>启动速度，配置后不能为负；null 表示未配置。</summary>
    [JsonPropertyName("StartVelocity")]
    public decimal? StartVelocity { get; set; }

    /// <summary>停止速度，配置后不能为负；null 表示未配置。</summary>
    [JsonPropertyName("StopVelocity")]
    public decimal? StopVelocity { get; set; }

    /// <summary>加速度，配置后必须大于零；null 表示未配置。</summary>
    [JsonPropertyName("Acceleration")]
    public decimal? Acceleration { get; set; }

    /// <summary>减速度，配置后必须大于零；null 表示未配置。</summary>
    [JsonPropertyName("Deceleration")]
    public decimal? Deceleration { get; set; }

    /// <summary>加速段变加速度，配置后不能为负，零值含义取决于速度曲线；null 表示未配置。</summary>
    [JsonPropertyName("AccelerationJerk")]
    public decimal? AccelerationJerk { get; set; }

    /// <summary>减速段变加速度，配置后不能为负，零值含义取决于速度曲线；null 表示未配置。</summary>
    [JsonPropertyName("DecelerationJerk")]
    public decimal? DecelerationJerk { get; set; }

}
