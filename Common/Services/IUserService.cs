using Common.Models;

namespace Common.Services;

public interface IUserService
{
    IReadOnlyList<UserAccount> GetUsers();

    bool Authenticate(string loginName, string password);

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
