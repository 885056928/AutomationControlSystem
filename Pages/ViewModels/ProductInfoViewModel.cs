using Common.Mvvm;
using Language.Services;

namespace Pages.ViewModels;

public enum EquipmentActivity
{
    NotReady,
    Standby,
    Production,
    Alarm,
    Setup,
    Unconfirmed
}

/// <summary>按当前登录会话累计互斥的设备状态时长。</summary>
public sealed class ProductInfoViewModel : ObservableObject
{
    public ProductInfoViewModel(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _lastTimestamp = _clock.GetTimestamp();
    }

    #region 属性
    private readonly TimeProvider _clock;
    private long _lastTimestamp;
    private TimeSpan _runtime, _standby, _production, _alarm, _setup, _unconfirmed;
    private EquipmentActivity _activity;
    private long? _producedUnits;
    public EquipmentActivity Activity => _activity;
    public TimeSpan Runtime => _runtime;
    public TimeSpan Standby => _standby;
    public TimeSpan Production => _production;
    public TimeSpan Alarm => _alarm;
    public TimeSpan Setup => _setup;
    public TimeSpan Unconfirmed => _unconfirmed;
    public long? ProducedUnits => _producedUnits;
    public double? UnitsPerHour => _producedUnits.HasValue && _production > TimeSpan.Zero
        ? _producedUnits.Value / _production.TotalHours
        : null;
    public string ActivityText => LanguageManager.GetString("Product_Activity_" + _activity);
    public string RuntimeText => FormatDuration(_runtime);
    public string StandbyText => FormatDuration(_standby);
    public string ProductionText => FormatDuration(_production);
    public string AlarmText => FormatDuration(_alarm);
    public string SetupText => FormatDuration(_setup);
    public string UnconfirmedText => FormatDuration(_unconfirmed);
    public string ProducedUnitsText => _producedUnits?.ToString("N0") ?? LanguageManager.GetString("Product_NoData");
    public string UnitsPerHourText => UnitsPerHour?.ToString("N0") ?? LanguageManager.GetString("Product_NoData");
    #endregion

    #region 命令
    #endregion

    #region 方法
    /// <summary>用单调时钟结算上一个已观察的状态。系统时间变更和界面刷新延迟不会重复计算。</summary>
    public void Update(EquipmentActivity activity, long? producedUnits)
    {
        var now = _clock.GetTimestamp();
        var elapsed = _clock.GetElapsedTime(_lastTimestamp, now);
        _lastTimestamp = now;

        if (_activity != EquipmentActivity.NotReady)
        {
            _runtime += elapsed;
            switch (_activity)
            {
                case EquipmentActivity.Standby: _standby += elapsed; break;
                case EquipmentActivity.Production: _production += elapsed; break;
                case EquipmentActivity.Alarm: _alarm += elapsed; break;
                case EquipmentActivity.Setup: _setup += elapsed; break;
                case EquipmentActivity.Unconfirmed: _unconfirmed += elapsed; break;
            }
        }

        _activity = activity;
        _producedUnits = producedUnits;
        RefreshDisplay();
    }

    public void RefreshDisplay()
    {
        OnPropertyChanged(nameof(ActivityText));
        OnPropertyChanged(nameof(RuntimeText));
        OnPropertyChanged(nameof(StandbyText));
        OnPropertyChanged(nameof(ProductionText));
        OnPropertyChanged(nameof(AlarmText));
        OnPropertyChanged(nameof(SetupText));
        OnPropertyChanged(nameof(UnconfirmedText));
        OnPropertyChanged(nameof(ProducedUnitsText));
        OnPropertyChanged(nameof(UnitsPerHourText));
    }

    private static string FormatDuration(TimeSpan duration) =>
        $"{duration.Ticks / TimeSpan.TicksPerHour:D2}:{duration.Minutes:D2}:{duration.Seconds:D2}";
    #endregion
}
