using Common.Mvvm;
using Language.Services;
using Common.Models;

namespace Pages.ViewModels;

public sealed class UserRoleOption : ObservableObject
{
    public UserRoleOption(UserRole role)
    {
        Role = role;
    }

    public UserRole Role { get; }

    public string DisplayName => LanguageManager.GetString(Role switch
    {
        UserRole.Developer => "Role_Developer",
        UserRole.Administrator => "Role_Administrator",
        UserRole.Engineer => "Role_Engineer",
        _ => "Role_Operator"
    });

    public override string ToString()
    {
        return DisplayName;
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(DisplayName));
    }
}
