using System.Globalization;
using Common.Mvvm;
using Tool.Models;

namespace Tool.ViewModels;

public sealed class DatabaseFieldViewModel : ObservableObject
{
    public DatabaseFieldViewModel(DatabaseColumn column, object? value, bool creating)
    {
        _column = column;
        _existingText = !creating && value is string;
        _value = value is byte[] blob ? Convert.ToHexString(blob) : value is null or DBNull ? "" : Convert.ToString(value, CultureInfo.CurrentCulture) ?? "";
        _initialValue = _value;_originalValue = value;
        _isNull = value is null or DBNull && column.IsNullable;
        CanUseDefault = creating && !column.IsGenerated && column.DefaultValue is not null;
        _useDefault = CanUseDefault;
    }

    #region 属性
    private readonly DatabaseColumn _column;
    private readonly bool _existingText;
    private readonly object? _originalValue;
    private readonly string _initialValue;
    private string _value;
    private bool _isNull;
    private bool _useDefault;
    public string Name => _column.Name;
    public string TypeName => _column.DeclaredType;
    public bool IsGenerated => _column.IsGenerated;
    public bool CanUseDefault { get; }
    public string Value { get => _value; set => SetProperty(ref _value, value); }
    public bool IsNull { get => _isNull; set { if (SetProperty(ref _isNull, value)) NotifyEditor(); } }
    public bool UseDefault { get => _useDefault; set { if (SetProperty(ref _useDefault, value)) NotifyEditor(); } }
    public bool CanEditValue => !IsGenerated && !IsNull && !UseDefault;
    public bool CanSetNull => !IsGenerated && _column.IsNullable && !UseDefault;
    #endregion
    #region 命令
    #endregion
    #region 方法
    /// <summary>将字段草稿转换为数据库值，保留显式 NULL、未改原值及已有文本的存储语义。</summary>
    public object? ParseValue()
    {
        // NULL 与空字符串不同，显式保留；SQLite 已有混合存储类型的文本不强制转换。
        if (IsNull) return null;
        if (_originalValue is not null and not DBNull && Value == _initialValue) return _originalValue;
        var type = _column.DeclaredType.ToUpperInvariant();
        if (_existingText || type.Contains("CHAR") || type.Contains("CLOB") || type.Contains("TEXT")) return Value;
        if (type.Contains("INT")) return long.Parse(Value, NumberStyles.Integer, CultureInfo.CurrentCulture);
        if (type.Contains("BLOB")) return Convert.FromHexString(string.Concat(Value.Where(character => !char.IsWhiteSpace(character))));
        // NUMERIC 和日期等类型交由 SQLite 处理，避免 double 转换丢失整数精度或拒绝合法文本。
        if (!type.Contains("REAL") && !type.Contains("FLOA") && !type.Contains("DOUB")) return Value;
        var number = double.Parse(Value, NumberStyles.Float, CultureInfo.CurrentCulture);
        if (!double.IsFinite(number)) throw new FormatException($"字段 {Name} 必须是有限数值。");
        return number;
    }
    /// <summary>通知空值和默认值选择引起的字段编辑权限变化。</summary>
    private void NotifyEditor()
    {
        OnPropertyChanged(nameof(CanEditValue));OnPropertyChanged(nameof(CanSetNull));
    }
    #endregion
}
