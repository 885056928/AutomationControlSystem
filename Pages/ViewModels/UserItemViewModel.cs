using Common.Models;
using Common.Mvvm;
using Language.Services;

namespace Pages.ViewModels;

public sealed class UserItemViewModel : ObservableObject
{
    public UserItemViewModel(UserAccount account)
    {
        Account = account;
    }

    #region 属性

    public UserAccount Account { get; }

    public string DisplayLabel => Account.DisplayLabel;

    public string RoleDisplayName => LanguageManager.GetString(Account.RoleKey);

    #endregion

    #region 命令

    #endregion

    #region 方法

    /// <summary>通知界面按当前语言重新显示用户角色名称。</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(RoleDisplayName));
    }

    #endregion
}
