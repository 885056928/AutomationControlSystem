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

    public UserAccount Account { get; }

    public string DisplayLabel => Account.DisplayLabel;

    public string RoleDisplayName => LanguageManager.GetString(Account.RoleKey);

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(RoleDisplayName));
    }
}
