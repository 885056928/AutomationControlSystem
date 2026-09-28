namespace Common.Models;

public enum UserRole
{
    Administrator,
    Engineer,
    Operator,
    Developer
}

public sealed class UserAccount
{
    public int Id { get; init; }

    public string LoginName { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public UserRole Role { get; init; }

    public bool IsEnabled { get; init; }

    public bool MustChangePassword { get; init; }

    public string DisplayLabel => $"{DisplayName} ({LoginName})";

    public override string ToString()
    {
        return DisplayLabel;
    }

    public string RoleKey => Role switch
    {
        UserRole.Developer => "Role_Developer",
        UserRole.Administrator => "Role_Administrator",
        UserRole.Engineer => "Role_Engineer",
        _ => "Role_Operator"
    };
}
