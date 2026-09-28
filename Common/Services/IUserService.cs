using Common.Models;

namespace Common.Services;

public interface IUserService
{
    UserAccount? CurrentUser { get; }

    event EventHandler? AccessChanged;

    void SignOut();
    void RefreshAccess();

    bool HasPermission(string permission);

    bool CanManageRole(UserRole role);

    bool CanConfigureRole(UserRole role);

    IReadOnlyDictionary<string, bool> GetRolePermissions(UserRole role);

    void SaveRolePermissions(UserRole role, IReadOnlyDictionary<string, bool> permissions);

    IReadOnlyList<UserAccount> GetUsers();

    bool Authenticate(string loginName, string password);

    void ChangePassword(string currentPassword, string newPassword);

    void AddUser(string loginName, string displayName, UserRole role, string password);

    void UpdateUser(int userId, string loginName, string displayName, UserRole role, bool isEnabled, string? newPassword);

    void DeleteUser(int userId);
}

public sealed class UserServiceException : Exception
{
    public UserServiceException(string resourceKey)
        : base(resourceKey)
    {
        ResourceKey = resourceKey;
    }

    public string ResourceKey { get; }
}
