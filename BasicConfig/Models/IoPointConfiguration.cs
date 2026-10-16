using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>IO 点位的本地配置；输入和输出使用同一模型，由配置文件区分。</summary>
public sealed class IoPointConfiguration
{
    /// <summary>所属控制器的逻辑标识；空字符串表示未指定，仅作配置保存，不自动选择或连接控制器。</summary>
    [JsonPropertyName("ControllerId")]
    public string ControllerId { get; set; } = string.Empty;

    /// <summary>点位编号，例如 I0000.00 或 Q0000.00，保留原始地址格式。</summary>
    [JsonPropertyName("ID")]
    public string Id { get; set; } = string.Empty;

    /// <summary>点位名称。</summary>
    [JsonPropertyName("Name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>点位用途说明。</summary>
    [JsonPropertyName("Description")]
    public string Description { get; set; } = string.Empty;

    /// <summary>所属分组。</summary>
    [JsonPropertyName("Group")]
    public string Group { get; set; } = string.Empty;

    /// <summary>现场接线的线标。</summary>
    [JsonPropertyName("Tube")]
    public string Tube { get; set; } = string.Empty;

    /// <summary>是否反向解释该点位的逻辑信号。</summary>
    [JsonPropertyName("Reverse")]
    public bool Reverse { get; set; }

    /// <summary>是否启用该点位，JSON 字段沿用 IsEnable。</summary>
    [JsonPropertyName("IsEnable")]
    public bool IsEnabled { get; set; } = true;
}
