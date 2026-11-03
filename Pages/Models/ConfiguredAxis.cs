using System.Globalization;
using BasicConfig.Models;
using Language.Services;
using RunTimeData.Models;

namespace Pages.Models;

/// <summary>轴配置与唯一匹配的运行状态；没有可靠回读时不显示为零位或关闭。</summary>
public sealed record ConfiguredAxis
{
    public required AxisConfiguration Configuration { get; init; }
    public AxisRuntimeState? Runtime { get; init; }
    public bool IsStateConfirmed { get; init; }
    public int AxisNo => Configuration.AxisNo;
    public string AxisName => Configuration.AxisName;
    public string Group => Configuration.Group;
    public string Description => Configuration.Description;
    public string Type => Configuration.Type;
    public bool IsMapped => Runtime is not null;
    private bool HasState => IsMapped && IsStateConfirmed;
    public decimal? Position => HasState ? Runtime!.Position : null;
    public decimal? CommandPosition => HasState ? Runtime!.CommandPosition : null;
    public bool? DriveAlarm => !HasState ? null : Runtime!.DriveAlarmActive ?? (Runtime.DriveAlarmCode.HasValue ? Runtime.DriveAlarmCode.Value != 0 : null);
    public string CommandPositionText => CommandPosition?.ToString("F3", CultureInfo.CurrentCulture) ?? UnknownText;
    public string ActualPositionText => Position?.ToString("F3", CultureInfo.CurrentCulture) ?? UnknownText;
    public string DriveAlarmText => HasState && Runtime!.DriveAlarmCode.HasValue ? Runtime.DriveAlarmCode.Value.ToString(CultureInfo.InvariantCulture) : UnknownText;
    public bool? IsEnabled => HasState ? Runtime!.IsEnabled : null;
    public bool? IsHomed => HasState ? Runtime!.IsHomed : null;
    public bool? IsMoving => HasState ? Runtime!.IsMoving : null;
    public bool? PositiveLimit => HasState ? Runtime!.PositiveLimit : null;
    public bool? NegativeLimit => HasState ? Runtime!.NegativeLimit : null;
    public bool? OriginSignal => HasState ? Runtime!.OriginSignal : null;
    public int? AlarmCode => HasState ? Runtime!.AlarmCode : null;
    public bool HasAlarm => HasState && (Runtime!.AlarmCode != 0 || DriveAlarm == true || !string.IsNullOrWhiteSpace(Runtime.AlarmMessage));
    private string UnknownText => LanguageManager.GetString(IsMapped ? "Motion_IoUnknown" : "Motion_IoUnmapped");
    public string PositionText => Position?.ToString(CultureInfo.CurrentCulture) ?? UnknownText;
    public string EnabledText => IsEnabled.HasValue ? LanguageManager.GetString(IsEnabled.Value ? "Motion_On" : "Motion_Off") : UnknownText;
    public string HomedText => HasState ? LanguageManager.GetString(Runtime!.IsHomed ? "Motion_On" : "Motion_Off") : UnknownText;
    public string MovingText => HasState ? LanguageManager.GetString(Runtime!.IsMoving ? "Motion_On" : "Motion_Off") : UnknownText;
    public string AlarmText => !HasState ? UnknownText : !HasAlarm ? LanguageManager.GetString("Motion_AxisNoAlarm")
        : Runtime!.AlarmCode != 0 || !string.IsNullOrWhiteSpace(Runtime.AlarmMessage) ? $"{Runtime.AlarmCode} {Runtime.AlarmMessage}"
        : LanguageManager.GetString("Motion_DriveAlarm") + " " + DriveAlarmText;
}

/// <summary>所选轴的只读速度参数，分组和字段键不依赖显示语言。</summary>
public sealed record AxisSpeedParameter(string GroupKey, string Key, string Title, string ValueText);
