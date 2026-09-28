using Common.Models;
using Common.Services;
using Common.Security;

namespace Tests;

internal sealed class FakeUserService : IUserService
{
    public UserAccount? CurrentUser { get; private set; } = new() { Id = 3, LoginName = "operator", Role = UserRole.Operator, IsEnabled = true };
    public event EventHandler? AccessChanged;
    public void RefreshAccess() { }
    public void SignOut() { CurrentUser = null; AccessChanged?.Invoke(this, EventArgs.Empty); }
    public bool HasPermission(string key) => CurrentUser is { } user &&
        (key is "UserManagement" or "PermissionManagement" ? user.Role is UserRole.Developer or UserRole.Administrator :
         key is "Stop" or "EmergencyStop" || PermissionCatalog.DefaultAllowed(user.Role, key));
    public bool CanManageRole(UserRole role) => CurrentUser is { } user && PermissionCatalog.CanManage(user.Role, role);
    public bool CanConfigureRole(UserRole role) => CurrentUser is { } user && PermissionCatalog.CanConfigure(user.Role, role);
    public IReadOnlyDictionary<string, bool> GetRolePermissions(UserRole role) => PermissionCatalog.Features.ToDictionary(f => f.Key, f => PermissionCatalog.DefaultAllowed(role, f.Key));
    public void SaveRolePermissions(UserRole role, IReadOnlyDictionary<string, bool> permissions) => throw new NotSupportedException("Use a real database for permission tests.");
    private readonly List<UserAccount> _users =
    [
        new UserAccount { Id = 1, LoginName = "admin", DisplayName = "管理员", Role = UserRole.Administrator, IsEnabled = true },
        new UserAccount { Id = 2, LoginName = "engineer", DisplayName = "工程师", Role = UserRole.Engineer, IsEnabled = true },
        new UserAccount { Id = 3, LoginName = "operator", DisplayName = "操作员", Role = UserRole.Operator, IsEnabled = true }
    ];

    public IReadOnlyList<UserAccount> GetUsers()
    {
        return _users;
    }

    public void ChangePassword(string currentPassword, string newPassword)
    {
    }

    public bool Authenticate(string loginName, string password)
    {
        CurrentUser = _users.FirstOrDefault(user =>
            user.IsEnabled
            && string.Equals(user.LoginName, loginName, StringComparison.OrdinalIgnoreCase)
            && password == "123456");
        return CurrentUser is not null;
    }

    public void AddUser(string loginName, string displayName, UserRole role, string password)
    {
        _users.Add(new UserAccount
        {
            Id = _users.Count + 1,
            LoginName = loginName,
            DisplayName = displayName,
            Role = role,
            IsEnabled = true
        });
    }

    public void UpdateUser(int userId, string loginName, string displayName, UserRole role, bool isEnabled, string? newPassword)
    {
        var index = _users.FindIndex(user => user.Id == userId);
        if (index < 0)
        {
            throw new UserServiceException("User_ErrorNotFound");
        }

        _users[index] = new UserAccount
        {
            Id = userId,
            LoginName = loginName,
            DisplayName = displayName,
            Role = role,
            IsEnabled = isEnabled
        };
    }

    public void DeleteUser(int userId)
    {
        _users.RemoveAll(user => user.Id == userId);
    }
}
