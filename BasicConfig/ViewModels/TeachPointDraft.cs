using System.Globalization;
using BasicConfig.Models;
using Common.Mvvm;

namespace BasicConfig.ViewModels;

public sealed class TeachPointDraft : ObservableObject
{
    public TeachPointDraft(TeachPointConfiguration? point, AxisConfiguration? axis)
    {
        _axis = axis;
        Name = point?.Name ?? string.Empty;
        _position = Format(point?.Position);
        Timeout = Format((point ?? new TeachPointConfiguration()).TimeoutSeconds);
        Velocity = Format(point?.Motion.Velocity);
        StartVelocity = Format(point?.Motion.StartVelocity);
        StopVelocity = Format(point?.Motion.StopVelocity);
        Acceleration = Format(point?.Motion.Acceleration);
        Deceleration = Format(point?.Motion.Deceleration);
        AccelerationJerk = Format(point?.Motion.AccelerationJerk);
        DecelerationJerk = Format(point?.Motion.DecelerationJerk);
    }

    #region 属性
    private AxisConfiguration? _axis;
    private string _position;
    public AxisConfiguration? Axis { get => _axis; set => SetProperty(ref _axis, value); }
    public string Position { get => _position; set => SetProperty(ref _position, value); }
    public string Name { get; set; }
    public string Timeout { get; set; }
    public string Velocity { get; set; }
    public string StartVelocity { get; set; }
    public string StopVelocity { get; set; }
    public string Acceleration { get; set; }
    public string Deceleration { get; set; }
    public string AccelerationJerk { get; set; }
    public string DecelerationJerk { get; set; }
    #endregion

    #region 命令
    #endregion

    #region 方法
    private static string Format(decimal? value) => value?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;

    /// <summary>保留输入文本直至保存，非法文本不会退回原有速度或位置。</summary>
    public TeachPointConfiguration Build()
    {
        var axis = Axis ?? throw new ArgumentException("请选择示教轴。");
        if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("请填写示教点名称。");
        if (!int.TryParse(Timeout, out var timeout) || timeout <= 0) throw new ArgumentException("超时须为正整数秒。");
        return new TeachPointConfiguration
        {
            Name = Name.Trim(), AxisName = axis.AxisName, AxisNo = axis.AxisNo, ControllerId = axis.ControllerId.Trim(),
            Position = ParseNumber(Position, "绝对位置"), TimeoutSeconds = timeout,
            Motion = new AxisMotionConfiguration
            {
                Velocity = ParseNumber(Velocity, "运行速度"),
                StartVelocity = ParseOptional(StartVelocity, "启动速度"), StopVelocity = ParseOptional(StopVelocity, "停止速度"),
                Acceleration = ParseOptional(Acceleration, "加速度"), Deceleration = ParseOptional(Deceleration, "减速度"),
                AccelerationJerk = ParseOptional(AccelerationJerk, "加速段变加速度"),
                DecelerationJerk = ParseOptional(DecelerationJerk, "减速段变加速度")
            }
        };
    }

    private static decimal? ParseOptional(string value, string field) => string.IsNullOrWhiteSpace(value) ? null : ParseNumber(value, field);

    private static decimal ParseNumber(string value, string field) => decimal.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var number)
        ? number : throw new ArgumentException($"{field}须填写有效数字。");
    #endregion
}
