using Common.Models;
using Common.Services;

namespace Tests;

internal sealed class FakeUserService : IUserService
{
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

    public bool Authenticate(string loginName, string password)
    {
        return _users.Any(user =>
            user.IsEnabled
            && string.Equals(user.LoginName, loginName, StringComparison.OrdinalIgnoreCase)
            && password == "123456");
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
