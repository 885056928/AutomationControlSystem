using BasicConfig.Models;
using Common.Mvvm;

namespace Tool.ViewModels;

/// <summary>保留原始输入文本，保存时解析，防止无效数值静默保留旧参数。</summary>
public sealed class SpeedParameterViewModel : ObservableObject
{
    internal SpeedParameterViewModel(string group, string key, string title, string value,
        Action<AxisSpeedConfiguration, string> apply, bool isBoolean = false)
    {
        Group = group; Key = key; Title = title; _value = value; _apply = apply; IsBoolean = isBoolean;
    }

    #region 属性
    private string _value;
    private readonly Action<AxisSpeedConfiguration, string> _apply;
    public string Group { get; }
    public string Key { get; }
    public string Title { get; }
    public bool IsBoolean { get; }
    public bool IsNumeric => !IsBoolean;
    public IReadOnlyList<string> BooleanOptions { get; } = ["未配置", "是", "否"];
    public bool IsEmpty => string.IsNullOrWhiteSpace(Value);
    public string Value
    {
        get => _value;
        set { if (SetProperty(ref _value, value)) OnPropertyChanged(nameof(IsEmpty)); }
    }
    #endregion
    #region 命令
    #endregion
    #region 方法
    /// <summary>按字段绑定的解析规则将当前输入写入候选速度配置，校验失败时向调用方抛出错误。</summary>
    internal void Apply(AxisSpeedConfiguration target) => _apply(target, Value);
    #endregion
}
