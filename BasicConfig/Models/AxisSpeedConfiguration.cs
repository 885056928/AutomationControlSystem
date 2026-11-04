using System.Text.Json.Serialization;

namespace BasicConfig.Models;

/// <summary>单轴速度配置。null 表示未配置，速度单位沿用该轴现场标定，不自动下发设备。</summary>
public sealed class AxisSpeedConfiguration : IJsonOnDeserialized
{
    /// <summary>轴编号，用于校验速度文件所属轴及迁移旧编号文件。</summary>
    [JsonRequired]
    [JsonPropertyName("AxisNo")]
    public int AxisNo { get; set; }

    /// <summary>轴名称，速度文件名称为轴名称加 Speed.json。</summary>
    [JsonRequired]
    [JsonPropertyName("AxisName")]
    public string AxisName { get; set; } = string.Empty;

    /// <summary>回原模式、速度、加速度、偏移和完成后的坐标处理。</summary>
    [JsonPropertyName("Home")]
    public AxisHomeConfiguration Home { get; set; } = new();

    /// <summary>兼容原有调用方的回零搜索速度属性，保存时仅写入 Home 子项。</summary>
    [JsonIgnore]
    public decimal? HomeVelocity { get => Home.SearchVelocity; set => Home.SearchVelocity = value; }

    /// <summary>兼容原有调用方的回零低速属性，保存时仅写入 Home 子项。</summary>
    [JsonIgnore]
    public decimal? HomeLowVelocity { get => Home.CrawlVelocity; set => Home.CrawlVelocity = value; }

    private decimal? _legacyHomeVelocity;
    private decimal? _legacyHomeLowVelocity;

    // 旧键只用于读取，getter 返回 null 使其不再写入；延迟迁移保证新旧键的顺序不影响优先级。
    [JsonInclude]
    [JsonPropertyName("HomeVelocity")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal decimal? LegacyHomeVelocity { get => null; set => _legacyHomeVelocity = value; }

    [JsonInclude]
    [JsonPropertyName("HomeLowVelocity")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal decimal? LegacyHomeLowVelocity { get => null; set => _legacyHomeLowVelocity = value; }

    void IJsonOnDeserialized.OnDeserialized()
    {
        // 显式空子项交由服务校验报错，不用默认对象掩盖错误；各子项兼容迁移彼此独立。
        if (Home is not null)
        {
            Home.SearchVelocity ??= _legacyHomeVelocity;
            Home.CrawlVelocity ??= _legacyHomeLowVelocity;
        }
        if (Relative is not null) Relative.Velocity ??= _legacyRelativeVelocity;
        if (Absolute is not null) Absolute.Velocity ??= _legacyAbsoluteVelocity;
    }

    /// <summary>相对运动速度曲线的七项参数。</summary>
    [JsonPropertyName("Relative")]
    public AxisRelativeMotionConfiguration Relative { get; set; } = new();

    /// <summary>兼容原有调用方的相对速度属性，保存时仅写入 Relative 子项。</summary>
    [JsonIgnore]
    public decimal? RelativeVelocity { get => Relative.Velocity; set => Relative.Velocity = value; }

    private decimal? _legacyRelativeVelocity;
    [JsonInclude]
    [JsonPropertyName("RelativeVelocity")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal decimal? LegacyRelativeVelocity { get => null; set => _legacyRelativeVelocity = value; }

    /// <summary>绝对运动速度曲线的七项参数，与 Relative 使用独立实例。</summary>
    [JsonPropertyName("Absolute")]
    public AxisMotionConfiguration Absolute { get; set; } = new();

    /// <summary>兼容原有调用方的绝对速度属性，保存时仅写入 Absolute 子项。</summary>
    [JsonIgnore]
    public decimal? AbsoluteVelocity { get => Absolute.Velocity; set => Absolute.Velocity = value; }

    private decimal? _legacyAbsoluteVelocity;
    [JsonInclude]
    [JsonPropertyName("AbsoluteVelocity")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal decimal? LegacyAbsoluteVelocity { get => null; set => _legacyAbsoluteVelocity = value; }

    /// <summary>速度运动曲线的七项参数，与相对、绝对运动及 Jog 参数独立。</summary>
    [JsonPropertyName("Velocity")]
    public AxisMotionConfiguration Velocity { get; set; } = new();

    /// <summary>手动 Jog 运动速度；未配置为 null，配置后必须大于零。</summary>
    [JsonPropertyName("JogVelocity")]
    public decimal? JogVelocity { get; set; }

    /// <summary>完整 Jog 曲线；旧文件缺失时由界面兼容读取 Velocity 和 JogVelocity。</summary>
    [JsonPropertyName("Jog")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AxisMotionConfiguration? Jog { get; set; }

    /// <summary>独立的往复运动曲线；旧文件缺失时兼容读取 Absolute，不自动写回。</summary>
    [JsonPropertyName("Reciprocating")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AxisMotionConfiguration? Reciprocating { get; set; }

}
