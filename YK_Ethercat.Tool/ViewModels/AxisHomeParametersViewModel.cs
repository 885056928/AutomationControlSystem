using System.Globalization;
using System.Text.Json.Nodes;
using Common.Mvvm;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>回零指令草稿；未提供的厂商配置保留所选轴的实际配置。</summary>
public sealed class AxisHomeParametersViewModel : ObservableObject
{
    internal AxisHomeParametersViewModel(Func<bool> canEdit, Action changed)
    {
        _canEdit = canEdit;
        _changed = changed;
    }

    #region 属性
    private readonly Func<bool> _canEdit;
    private readonly Action _changed;
    private bool _clearPositionAfterHome = true;
    public bool IsEditable => _canEdit();
    private string _mode = "35";
    public string Mode
    {
        get => _mode;
        set => SetInput(ref _mode, value, nameof(Mode));
    }
    private string _searchVelocity = "100";
    public string SearchVelocity
    {
        get => _searchVelocity;
        set => SetInput(ref _searchVelocity, value, nameof(SearchVelocity));
    }
    private string _crawlVelocity = "10";
    public string CrawlVelocity
    {
        get => _crawlVelocity;
        set => SetInput(ref _crawlVelocity, value, nameof(CrawlVelocity));
    }
    private string _acceleration = "10000";
    public string Acceleration
    {
        get => _acceleration;
        set => SetInput(ref _acceleration, value, nameof(Acceleration));
    }
    private string _jerk = "1000000";
    public string Jerk
    {
        get => _jerk;
        set => SetInput(ref _jerk, value, nameof(Jerk));
    }
    private string _offset = "0";
    public string Offset
    {
        get => _offset;
        set => SetInput(ref _offset, value, nameof(Offset));
    }
    public bool ClearPositionAfterHome
    {
        get => _clearPositionAfterHome;
        set
        {
            if (IsEditable && SetProperty(ref _clearPositionAfterHome, value)) _changed();
        }
    }
    public bool IsValid => string.IsNullOrEmpty(ValidationMessage);
    public string ValidationMessage
    {
        get
        {
            if (!int.TryParse(Mode, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return "回零模式必须为控制器支持的整数模式编号。";
            if (!IsNumber(SearchVelocity, true)) return "搜索速度必须大于零。";
            if (!IsNumber(CrawlVelocity, true)) return "爬行速度必须大于零。";
            if (!IsNumber(Acceleration, true)) return "加速度必须大于零。";
            if (!IsNumber(Jerk, false)) return "变加速度必须为不小于零的有限数值。";
            if (!double.TryParse(Offset, NumberStyles.Float, CultureInfo.InvariantCulture, out var offset) || !double.IsFinite(offset)) return "回零偏移必须为有限数值。";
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

    private static bool IsNumber(string text, bool positive)
    {
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && double.IsFinite(value) && (positive ? value > 0 : value >= 0);
    }

    /// <summary>原点完成后清坐标使用 keep_position/logic_position，不能误用清编码器值的 clear_encoder。</summary>
    internal void ApplyTo(JsonObject config)
    {
        if (!IsValid) throw new ArgumentException(ValidationMessage);
        config["mode"] = int.Parse(Mode, CultureInfo.InvariantCulture);
        config["vel_high"] = double.Parse(SearchVelocity, CultureInfo.InvariantCulture);
        config["vel_low"] = double.Parse(CrawlVelocity, CultureInfo.InvariantCulture);
        config["acceleration"] = double.Parse(Acceleration, CultureInfo.InvariantCulture);
        config["jerk"] = double.Parse(Jerk, CultureInfo.InvariantCulture);
        config["offset"] = double.Parse(Offset, CultureInfo.InvariantCulture);
        config["keep_position"] = ClearPositionAfterHome ? "YKE_FALSE" : "YKE_TRUE";
        if (ClearPositionAfterHome) config["logic_position"] = 0;
    }

    internal void RefreshEditableState()
    {
        OnPropertyChanged(nameof(IsEditable));
    }
    #endregion
}
