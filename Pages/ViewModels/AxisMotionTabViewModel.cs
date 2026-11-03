using System.Collections.ObjectModel;
using System.Globalization;
using Common.Mvvm;
using Language.Services;

namespace Pages.ViewModels;

/// <summary>一个选项卡的独立参数草稿；只有触发运动时解析，不修改配置文件。</summary>
public sealed class AxisMotionTabViewModel
{
    public AxisMotionTabViewModel(string key) => Key = key;
    #region 属性
    public string Key { get; }
    public ObservableCollection<AxisMotionParameterViewModel> Parameters { get; } = [];
    #endregion

    #region 命令
    #endregion

    #region 方法
    /// <summary>只解析当前草稿；空白保留为 null，避免虚构控制器实际参数。</summary>
    public decimal? Number(string key)
    {
        var field = Parameters.Single(parameter => parameter.Key == key);
        if (string.IsNullOrWhiteSpace(field.Value)) return null;
        if (!decimal.TryParse(field.Value, NumberStyles.Float, CultureInfo.CurrentCulture, out var value))
            throw new ArgumentException(field.Title + "：" + LanguageManager.GetString("Motion_InvalidNumbers"));
        return value;
    }
    public bool? Flag(string key) => Parameters.Single(parameter => parameter.Key == key).BooleanValue;
    #endregion
}

/// <summary>参数名称由语言资源提供；空输入表示本次指令沿用控制器当前值。</summary>
public sealed class AxisMotionParameterViewModel : ObservableObject
{
    public AxisMotionParameterViewModel(string key, string titleKey, object? value, bool boolean = false)
    {
        Key = key;
        _titleKey = titleKey;
        IsBoolean = boolean;
        _value = value is IFormattable number ? number.ToString(null, CultureInfo.CurrentCulture) : value?.ToString() ?? string.Empty;
        _booleanValue = value as bool?;
    }

    #region 属性
    private readonly string _titleKey;
    private string _value;
    private bool? _booleanValue;
    public string Key { get; }
    public string Title => LanguageManager.GetString(_titleKey);
    public bool IsBoolean { get; }
    public string Value { get => _value; set => SetProperty(ref _value, value); }
    public bool? BooleanValue { get => _booleanValue; set => SetProperty(ref _booleanValue, value); }
    #endregion

    #region 命令
    #endregion

    #region 方法
    public void RefreshTitle() => OnPropertyChanged(nameof(Title));
    #endregion
}
