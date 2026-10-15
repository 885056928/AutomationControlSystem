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
    /// <summary>用户表主键，唯一标识账号。</summary>
    public int Id { get; init; }

    /// <summary>用于认证的登录名，不区分大小写。</summary>
    public string LoginName { get; init; } = string.Empty;

    /// <summary>界面显示的用户名称。</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>账号角色，决定固定管理层级和可用功能范围。</summary>
    public UserRole Role { get; init; }

    /// <summary>账号是否启用；禁用账号不能登录或继续执行受控操作。</summary>
    public bool IsEnabled { get; init; }

    /// <summary>组合显示名称和登录名，供用户选择与提示使用。</summary>
    public string DisplayLabel => $"{DisplayName} ({LoginName})";

    public override string ToString()
    {
        return DisplayLabel;
    }

    /// <summary>角色对应的语言资源键，用于本地化显示。</summary>
    public string RoleKey => Role switch
    {
        UserRole.Developer => "Role_Developer",
        UserRole.Administrator => "Role_Administrator",
        UserRole.Engineer => "Role_Engineer",
        _ => "Role_Operator"
    };
}
