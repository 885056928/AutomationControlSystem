using Common.Mvvm;
using Common.Security;
using Language.Services;

namespace Pages.ViewModels;

public sealed class PermissionItemViewModel : ObservableObject
{
    public PermissionItemViewModel(FeaturePermission feature, bool allowed, bool canGrant)
    {
        Feature = feature;
        _isAllowed = allowed;
        CanGrant = canGrant;
    }

    #region 属性

    private bool _isAllowed;

    public FeaturePermission Feature { get; }
    public string Key => Feature.Key;
    public string Title => LanguageManager.GetString(Feature.ResourceKey);
    public string Group => LanguageManager.GetString(Feature.GroupKey);
    public bool CanGrant { get; private set; }
    // 不可授予的权限仍允许撤销已有授权，避免权限收回后无法取消旧勾选。
    public bool CanEdit => CanGrant || IsAllowed;
    public bool IsAllowed
    {
        get => _isAllowed;
        set
        {
            if (value && !CanGrant && !_isAllowed) return;
            if (SetProperty(ref _isAllowed, value)) OnPropertyChanged(nameof(CanEdit));
        }
    }

    #endregion

    #region 命令

    #endregion

    #region 方法

    /// <summary>更新当前权限是否可授予，并通知勾选项重新评估可编辑状态。</summary>
    public void RefreshAccess(bool canGrant)
    {
        CanGrant = canGrant;
        OnPropertyChanged(nameof(CanGrant));
        OnPropertyChanged(nameof(CanEdit));
    }

    /// <summary>通知权限标题和分组标题按当前语言重新显示。</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Group));
    }

    #endregion
}
