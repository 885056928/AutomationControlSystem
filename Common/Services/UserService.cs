using Common.Security;
using Common.Data;
using Common.Models;

namespace Common.Services;

public sealed class UserService : IUserService
{
    private readonly UserRepository _repository;
    private static readonly object MutationLock = new();
    private int? _currentUserId;
    private long _accessRevision;

    public event EventHandler? AccessChanged;

    public void RefreshAccess()
    {
        var revision = _repository.GetAccessRevision();
        if (revision == _accessRevision) return;
        _accessRevision = revision;
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public UserAccount? CurrentUser => _currentUserId is { } id
        ? _repository.GetUsers().FirstOrDefault(user => user.Id == id && user.IsEnabled)
        : null;

    public void SignOut()
    {
        _currentUserId = null;
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool CanManageRole(UserRole role) => CurrentUser is { } actor && PermissionCatalog.CanManage(actor.Role, role);

    public bool CanConfigureRole(UserRole role) => CurrentUser is { } actor && PermissionCatalog.CanConfigure(actor.Role, role);

    public bool HasPermission(string permission)
    {
        var actor = CurrentUser;
        if (actor is null) return false;
        if (permission is "UserManagement" or "PermissionManagement")
            return actor.Role is UserRole.Developer or UserRole.Administrator;
        // Stopping must remain available to every authenticated operator.
        if (permission is "Stop" or "EmergencyStop") return true;
        if (!PermissionCatalog.IsKnown(permission)) return false;
        if (actor.Role == UserRole.Developer) return true;
        var grants = _repository.GetRolePermissions(actor.Role);
        return grants.TryGetValue(permission, out var allowed) ? allowed : PermissionCatalog.DefaultAllowed(actor.Role, permission);
    }

    public IReadOnlyDictionary<string, bool> GetRolePermissions(UserRole role)
    {
        Require(CanConfigureRole(role));
        var grants = _repository.GetRolePermissions(role);
        return PermissionCatalog.Features.ToDictionary(feature => feature.Key,
            feature => grants.TryGetValue(feature.Key, out var allowed) ? allowed : PermissionCatalog.DefaultAllowed(role, feature.Key));
    }

    public void SaveRolePermissions(UserRole role, IReadOnlyDictionary<string, bool> permissions)
    {
        lock (MutationLock)
        {
            Require(CanConfigureRole(role));
            ArgumentNullException.ThrowIfNull(permissions);
            Require(permissions.Keys.All(PermissionCatalog.IsKnown));
            var existing = GetRolePermissions(role);
            // An administrator can revoke any lower-role grant, but cannot newly grant a feature they lack.
            Require(permissions.All(pair => !pair.Value || existing[pair.Key] || HasPermission(pair.Key)));
            _repository.SaveRolePermissions(role, permissions);
        }
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void Require(bool allowed)
    {
        if (!allowed) throw new UserServiceException("Permission_Denied");
    }

    private void ProtectLastDeveloper(UserAccount target, UserRole replacementRole, bool enabled)
    {
        if (target.Role == UserRole.Developer && target.IsEnabled &&
            (replacementRole != UserRole.Developer || !enabled) &&
            _repository.GetUsers().Count(user => user.Role == UserRole.Developer && user.IsEnabled) <= 1)
            throw new UserServiceException("User_ErrorLastDeveloper");
    }

    public UserService(UserRepository repository)
    {
        _repository = repository;
        _accessRevision = repository.GetAccessRevision();
    }

    public IReadOnlyList<UserAccount> GetUsers()
    {
        return _repository.GetUsers();
    }

    public bool Authenticate(string loginName, string password)
    {
        _currentUserId = null;
        var user = _repository.GetByLoginName(loginName);
        if (user is null || !user.IsEnabled)
        {
            AccessChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        var passwordData = _repository.GetPassword(loginName);
        var authenticated = passwordData is not null
            && PasswordHasher.VerifyPassword(password, passwordData.Value.Hash, passwordData.Value.Salt);
        if (authenticated) _currentUserId = user!.Id;
        AccessChanged?.Invoke(this, EventArgs.Empty);
        return authenticated;
    }

    public void AddUser(string loginName, string displayName, UserRole role, string password)
    {
        lock (MutationLock)
        {
            Require(CanManageRole(role));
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
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateUser(int userId, string loginName, string displayName, UserRole role, bool isEnabled, string? newPassword)
    {
        lock (MutationLock)
        {
            var normalizedLoginName = loginName.Trim();
            var normalizedDisplayName = displayName.Trim();
            ValidateUserFields(normalizedLoginName, normalizedDisplayName, newPassword, requirePassword: false);

            var currentUser = _repository.GetUsers().FirstOrDefault(user => user.Id == userId)
                ?? throw new UserServiceException("User_ErrorNotFound");
            Require(CanManageRole(currentUser.Role) && CanManageRole(role));
            ProtectLastDeveloper(currentUser, role, isEnabled);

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
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DeleteUser(int userId)
    {
        lock (MutationLock)
        {
            var users = _repository.GetUsers();
            var target = users.FirstOrDefault(user => user.Id == userId)
                ?? throw new UserServiceException("User_ErrorNotFound");
            Require(CanManageRole(target.Role));
            ProtectLastDeveloper(target, target.Role, false);
            if (_currentUserId == userId) throw new UserServiceException("User_ErrorCannotDeleteSelf");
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
        AccessChanged?.Invoke(this, EventArgs.Empty);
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
