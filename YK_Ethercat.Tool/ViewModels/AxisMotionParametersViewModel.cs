using System.Globalization;
using System.Text.Json.Nodes;
using Common.Mvvm;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>一个运动选项卡的独立速度草稿，只组装当前指令，不持久化或改写控制器默认参数。</summary>
public sealed class AxisMotionParametersViewModel : ObservableObject
{
    internal AxisMotionParametersViewModel(Func<bool> canEdit, Action changed)
    {
        _canEdit = canEdit;
        _changed = changed;
    }

    #region 属性
    private readonly Func<bool> _canEdit;
    private readonly Action _changed;
    public bool IsEditable => _canEdit();
    private string _velocity = "100";
    public string Velocity
    {
        get => _velocity;
        set => SetInput(ref _velocity, value, nameof(Velocity));
    }
    private string _startVelocity = "0";
    public string StartVelocity
    {
        get => _startVelocity;
        set => SetInput(ref _startVelocity, value, nameof(StartVelocity));
    }
    private string _stopVelocity = "0";
    public string StopVelocity
    {
        get => _stopVelocity;
        set => SetInput(ref _stopVelocity, value, nameof(StopVelocity));
    }
    private string _acceleration = "10000";
    public string Acceleration
    {
        get => _acceleration;
        set => SetInput(ref _acceleration, value, nameof(Acceleration));
    }
    private string _deceleration = "10000";
    public string Deceleration
    {
        get => _deceleration;
        set => SetInput(ref _deceleration, value, nameof(Deceleration));
    }
    private string _accelerationJerk = "1000000";
    public string AccelerationJerk
    {
        get => _accelerationJerk;
        set => SetInput(ref _accelerationJerk, value, nameof(AccelerationJerk));
    }
    private string _decelerationJerk = "1000000";
    public string DecelerationJerk
    {
        get => _decelerationJerk;
        set => SetInput(ref _decelerationJerk, value, nameof(DecelerationJerk));
    }
    public bool IsValid => string.IsNullOrEmpty(ValidationMessage);
    public string ValidationMessage
    {
        get
        {
            if (!IsValidNumber(Velocity, true)) return "运行速度必须为大于零的有限数值。";
            if (!IsValidNumber(StartVelocity, false)) return "启动速度必须为不小于零的有限数值。";
            if (!IsValidNumber(StopVelocity, false)) return "停止速度必须为不小于零的有限数值。";
            if (!IsValidNumber(Acceleration, true)) return "加速度必须为大于零的有限数值。";
            if (!IsValidNumber(Deceleration, true)) return "减速度必须为大于零的有限数值。";
            if (!IsValidNumber(AccelerationJerk, false)) return "加速段变加速度必须为不小于零的有限数值。";
            if (!IsValidNumber(DecelerationJerk, false)) return "减速段变加速度必须为不小于零的有限数值。";
            return string.Empty;
        }
    }
    #endregion

    #region 方法
    private void SetInput(ref string field, string value, string name)
    {
        if (!IsEditable || !SetProperty(ref field, value, name)) return;
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(IsValid));
        _changed();
    }

    private static bool IsValidNumber(string text, bool positive)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && double.IsFinite(value) && (positive ? value > 0 : value >= 0);
    }

    /// <summary>沿用厂商完整参数模板中的曲线与保留字段，仅替换页面提供的七项速度参数。</summary>
    internal void ApplyTo(JsonObject motion)
    {
        if (!IsValid) throw new ArgumentException(ValidationMessage);
        motion["velocity"] = double.Parse(Velocity, CultureInfo.InvariantCulture);
        motion["start_velocity"] = double.Parse(StartVelocity, CultureInfo.InvariantCulture);
        motion["stop_velocity"] = double.Parse(StopVelocity, CultureInfo.InvariantCulture);
        motion["acceleration"] = double.Parse(Acceleration, CultureInfo.InvariantCulture);
        motion["deceleration"] = double.Parse(Deceleration, CultureInfo.InvariantCulture);
        motion["jerk_acc"] = double.Parse(AccelerationJerk, CultureInfo.InvariantCulture);
        motion["jerk_dec"] = double.Parse(DecelerationJerk, CultureInfo.InvariantCulture);
    }

    internal void RefreshEditableState()
    {
        OnPropertyChanged(nameof(IsEditable));
    }
    #endregion
}
