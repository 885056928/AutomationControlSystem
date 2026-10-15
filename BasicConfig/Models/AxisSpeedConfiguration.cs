using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>单轴速度配置。null 表示未配置，速度单位沿用该轴现场标定，不自动下发设备。</summary>
public sealed class AxisSpeedConfiguration
{
    /// <summary>轴编号，也是速度文件的稳定标识。</summary>
    [JsonRequired]
    [JsonPropertyName("AxisNo")]
    public int AxisNo { get; set; }

    /// <summary>轴名称，仅用于辨识，不参与文件路径拼接。</summary>
    [JsonRequired]
    [JsonPropertyName("AxisName")]
    public string AxisName { get; set; } = string.Empty;

    /// <summary>回零搜索速度；未配置为 null，配置后必须大于零。</summary>
    [JsonPropertyName("HomeVelocity")]
    public decimal? HomeVelocity { get; set; }

    /// <summary>回零低速定位速度；未配置为 null，配置后必须大于零。</summary>
    [JsonPropertyName("HomeLowVelocity")]
    public decimal? HomeLowVelocity { get; set; }

    /// <summary>相对运动速度；未配置为 null，配置后必须大于零。</summary>
    [JsonPropertyName("RelativeVelocity")]
    public decimal? RelativeVelocity { get; set; }

    /// <summary>绝对运动速度；未配置为 null，配置后必须大于零。</summary>
    [JsonPropertyName("AbsoluteVelocity")]
    public decimal? AbsoluteVelocity { get; set; }

    /// <summary>手动 Jog 运动速度；未配置为 null，配置后必须大于零。</summary>
    [JsonPropertyName("JogVelocity")]
    public decimal? JogVelocity { get; set; }

}
