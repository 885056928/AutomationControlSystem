using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>轴的本地参数配置，轴类型保留字符串以支持不同控制卡的类型名称。</summary>
public sealed class AxisConfiguration
{
    /// <summary>所属控制器的逻辑标识；空字符串表示未指定，仅作配置保存，不自动选择或连接控制器。</summary>
    [JsonPropertyName("ControllerId")]
    public string ControllerId { get; set; } = string.Empty;

    /// <summary>轴编号，例如 0。</summary>
    [JsonPropertyName("AxisNo")]
    public int AxisNo { get; set; }

    /// <summary>轴名称，例如 X。</summary>
    [JsonPropertyName("AxisName")]
    public string AxisName { get; set; } = string.Empty;

    /// <summary>轴的用途说明。</summary>
    [JsonPropertyName("Description")]
    public string Description { get; set; } = string.Empty;

    /// <summary>轴所属的业务分组。</summary>
    [JsonPropertyName("Group")]
    public string Group { get; set; } = string.Empty;

    /// <summary>轴类型名称，例如 EtelAxis；此字段不自动创建或连接驱动。</summary>
    [JsonPropertyName("Type")]
    public string Type { get; set; } = string.Empty;
}
