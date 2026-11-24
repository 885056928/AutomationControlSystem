using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>以现场轴坐标单位记录的单轴绝对示教点。</summary>
public sealed record TeachPointConfiguration
{
    [JsonRequired, JsonPropertyName("Name")]
    public string Name { get; init; } = string.Empty;
    [JsonRequired, JsonPropertyName("AxisName")]
    public string AxisName { get; init; } = string.Empty;
    [JsonRequired, JsonPropertyName("AxisNo")]
    public int AxisNo { get; init; }
    [JsonRequired, JsonPropertyName("ControllerId")]
    public string ControllerId { get; init; } = string.Empty;
    [JsonRequired, JsonPropertyName("Position")]
    public decimal Position { get; init; }
    [JsonPropertyName("TimeoutSeconds")]
    public int TimeoutSeconds { get; init; } = 30;
    [JsonRequired, JsonPropertyName("Motion")]
    public AxisMotionConfiguration Motion { get; init; } = new();
}
