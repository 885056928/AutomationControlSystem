using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>现场阀的单输出接线和两个独立到位传感器配置。</summary>
public sealed class SolenoidValveConfiguration
{
    [JsonPropertyName("ID")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("Name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("OutputId")]
    public string OutputId { get; init; } = string.Empty;

    [JsonPropertyName("ExtendedInputId")]
    public string ExtendedInputId { get; init; } = string.Empty;

    [JsonPropertyName("RetractedInputId")]
    public string RetractedInputId { get; init; } = string.Empty;

    /// <summary>使用反向设置换算后的输出逻辑值。启用前必须明确填写伸出对应 ON 或 OFF。</summary>
    [JsonPropertyName("ExtendOn")]
    public bool? ExtendOn { get; init; }

    /// <summary>输出已回读后等待传感器的时间，单位为毫秒。</summary>
    [JsonPropertyName("TimeoutMs")]
    public int TimeoutMs { get; init; } = 3000;

    [JsonPropertyName("IsEnable")]
    public bool IsEnabled { get; init; }
}
