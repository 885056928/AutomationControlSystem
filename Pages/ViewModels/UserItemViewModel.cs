using Common.Models;
using Common.Mvvm;
using Language.Services;

namespace Pages.ViewModels;

public sealed class UserItemViewModel : ObservableObject
{
    #region 属性

    public UserAccount Account { get; }

    public string DisplayLabel => Account.DisplayLabel;

    public string RoleDisplayName => LanguageManager.GetString(Account.RoleKey);

    #endregion

    #region 命令

    #endregion

    #region 方法

    public UserItemViewModel(UserAccount account)
    {
        Account = account;
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(RoleDisplayName));
    }

    #endregion
}
