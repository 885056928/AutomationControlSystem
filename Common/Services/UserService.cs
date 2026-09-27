using Common.Security;
using Common.Data;
using Common.Models;

namespace Common.Services;

public sealed class UserService : IUserService
{
    private readonly UserRepository _repository;

    public UserService(UserRepository repository)
    {
        _repository = repository;
    }

    public IReadOnlyList<UserAccount> GetUsers()
    {
        return _repository.GetUsers();
    }

    public bool Authenticate(string loginName, string password)
    {
        var user = _repository.GetByLoginName(loginName);
        if (user is null || !user.IsEnabled)
        {
            return false;
        }

        var passwordData = _repository.GetPassword(loginName);
        return passwordData is not null
            && PasswordHasher.VerifyPassword(password, passwordData.Value.Hash, passwordData.Value.Salt);
    }

    public void AddUser(string loginName, string displayName, UserRole role, string password)
    {
        var normalizedLoginName = loginName.Trim();
        var normalizedDisplayName = displayName.Trim();
        ValidateUserFields(normalizedLoginName, normalizedDisplayName, password, requirePassword: true);

        if (_repository.GetByLoginName(normalizedLoginName) is not null)
        {
            throw new UserServiceException("User_ErrorDuplicateLoginName");
        }

        var (hash, salt) = PasswordHasher.HashPassword(password);
        _repository.AddUser(normalizedLoginName, normalizedDisplayName, role, hash, salt);
    }

    public void UpdateUser(int userId, string loginName, string displayName, UserRole role, bool isEnabled, string? newPassword)
    {
        var normalizedLoginName = loginName.Trim();
        var normalizedDisplayName = displayName.Trim();
        ValidateUserFields(normalizedLoginName, normalizedDisplayName, newPassword, requirePassword: false);

        var currentUser = _repository.GetUsers().FirstOrDefault(user => user.Id == userId)
            ?? throw new UserServiceException("User_ErrorNotFound");

        var duplicateUser = _repository.GetByLoginName(normalizedLoginName);
        if (duplicateUser is not null && duplicateUser.Id != userId)
        {
            throw new UserServiceException("User_ErrorDuplicateLoginName");
        }

        string hash;
        string salt;

        if (string.IsNullOrWhiteSpace(newPassword))
        {
            var currentPassword = _repository.GetPassword(currentUser.LoginName)
                ?? throw new UserServiceException("User_ErrorNotFound");
            hash = currentPassword.Hash;
            salt = currentPassword.Salt;
        }
        else
        {
            (hash, salt) = PasswordHasher.HashPassword(newPassword);
        }

        _repository.UpdateUser(userId, normalizedLoginName, normalizedDisplayName, role, isEnabled, hash, salt);
    }

    public void DeleteUser(int userId)
    {
        var users = _repository.GetUsers();
        if (users.Count <= 1)
        {
            throw new UserServiceException("User_ErrorLastUser");
        }

        if (users.All(user => user.Id != userId))
        {
            throw new UserServiceException("User_ErrorNotFound");
        }

        _repository.DeleteUser(userId);
    }

    private static void ValidateUserFields(string loginName, string displayName, string? password, bool requirePassword)
    {
        if (string.IsNullOrWhiteSpace(loginName) || string.IsNullOrWhiteSpace(displayName))
        {
            throw new UserServiceException("User_ErrorRequired");
        }

        if (requirePassword && string.IsNullOrWhiteSpace(password))
        {
            throw new UserServiceException("User_ErrorPasswordRequired");
        }

        if (!string.IsNullOrWhiteSpace(password) && password.Length < 6)
        {
            throw new UserServiceException("User_ErrorPasswordLength");
        }
    }
}
