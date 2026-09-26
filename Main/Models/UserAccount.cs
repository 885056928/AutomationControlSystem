using Language.Services;

namespace Main.Models;

public enum UserRole
{
    Administrator,
    Engineer,
    Operator
}

public sealed class UserAccount
{
    public int Id { get; init; }

    public string LoginName { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public UserRole Role { get; init; }

    public bool IsEnabled { get; init; }

    public string DisplayLabel => $"{DisplayName} ({LoginName})";

    public string RoleDisplayName => LanguageManager.GetString(RoleKey);

    public override string ToString()
    {
        return DisplayLabel;
    }

    public string RoleKey => Role switch
    {
        UserRole.Administrator => "Role_Administrator",
        UserRole.Engineer => "Role_Engineer",
        _ => "Role_Operator"
    };
}
