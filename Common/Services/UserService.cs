using Common.Security;
using Common.Data;
using Common.Models;

namespace Common.Services;

public sealed class UserService : IUserService
{
    private const int MaxFailedLoginAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(5);
    private static readonly object MutationLock = new();

    private readonly UserRepository _repository;
    private readonly Dictionary<UserRole, IReadOnlyDictionary<string, bool>> _permissionCache = [];
    private int? _currentUserId;
    private UserAccount? _currentUser;
    private long _accessRevision;
    private DateTimeOffset _lastPassiveRefreshUtc = DateTimeOffset.MinValue;

    public UserService(UserRepository repository)
    {
        _repository = repository;
        _accessRevision = repository.GetAccessRevision();
    }

    public event EventHandler? AccessChanged;

    public UserAccount? CurrentUser => _currentUser;

    public void RefreshAccess()
    {
        var revision = _repository.GetAccessRevision();
        if (revision == _accessRevision)
        {
            return;
        }

        _accessRevision = revision;
        _currentUser = _currentUserId is { } id ? _repository.GetById(id) : null;
        if (_currentUser is { IsEnabled: false })
        {
            _currentUser = null;
            _currentUserId = null;
        }

        _permissionCache.Clear();
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SignOut()
    {
        _currentUserId = null;
        _currentUser = null;
        _permissionCache.Clear();
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool CanManageRole(UserRole role)
    {
        EnsureAccessFresh();
        return CurrentUser is { } actor && PermissionCatalog.CanManage(actor.Role, role);
    }

    public bool CanConfigureRole(UserRole role)
    {
        EnsureAccessFresh();
        return CurrentUser is { } actor && PermissionCatalog.CanConfigure(actor.Role, role);
    }

    public bool HasPermission(string permission)
    {
        EnsureAccessFresh();
        var actor = CurrentUser;
        if (actor is null)
        {
            return false;
        }

        if (permission is "UserManagement" or "PermissionManagement")
        {
            return actor.Role is UserRole.Developer or UserRole.Administrator;
        }

        // Stopping must remain available to every authenticated operator.
        if (permission is "Stop" or "EmergencyStop")
        {
            return true;
        }

        if (!PermissionCatalog.IsKnown(permission))
        {
            return false;
        }

        if (actor.Role == UserRole.Developer)
        {
            return true;
        }

        var grants = GetCachedRolePermissions(actor.Role);
        return grants.TryGetValue(permission, out var allowed)
            ? allowed
            : PermissionCatalog.DefaultAllowed(actor.Role, permission);
    }

    public IReadOnlyDictionary<string, bool> GetRolePermissions(UserRole role)
    {
        Require(CanConfigureRole(role));
        return GetCachedRolePermissions(role);
    }

    public void SaveRolePermissions(UserRole role, IReadOnlyDictionary<string, bool> permissions)
    {
        RefreshAccess();
        lock (MutationLock)
        {
            Require(CanConfigureRole(role));
            ArgumentNullException.ThrowIfNull(permissions);
            Require(permissions.Keys.All(PermissionCatalog.IsKnown));
            var existing = GetRolePermissions(role);
            // An administrator can revoke any lower-role grant, but cannot newly grant a feature they lack.
            Require(permissions.All(pair => !pair.Value || existing[pair.Key] || HasPermission(pair.Key)));
            _repository.SaveRolePermissions(role, permissions);
            _permissionCache.Remove(role);
        }

        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<UserAccount> GetUsers() => _repository.GetUsers();

    public bool Authenticate(string loginName, string password)
    {
        _currentUserId = null;
        _currentUser = null;
        _permissionCache.Clear();

        var user = _repository.GetByLoginName(loginName);
        if (user is null || !user.IsEnabled)
        {
            AccessChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        var authenticationData = _repository.GetAuthenticationData(loginName);
        if (authenticationData is null || !authenticationData.IsEnabled)
        {
            AccessChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var failedLoginCount = authenticationData.LockoutUntil is { } lockoutUntil && lockoutUntil > now
            ? authenticationData.FailedLoginCount
            : authenticationData.LockoutUntil is not null
                ? 0
                : authenticationData.FailedLoginCount;

        if (authenticationData.LockoutUntil is { } activeLockout && activeLockout > now)
        {
            AccessChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        var authenticated = PasswordHasher.VerifyPassword(
            password,
            authenticationData.Hash,
            authenticationData.Salt);

        if (!authenticated)
        {
            failedLoginCount++;
            DateTimeOffset? nextLockout = failedLoginCount >= MaxFailedLoginAttempts
                ? now.Add(LockoutDuration)
                : null;
            _repository.RecordLoginFailure(user.Id, failedLoginCount, nextLockout);
            AccessChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        _repository.RecordLoginSuccess(user.Id);
        _currentUserId = user.Id;
        _currentUser = user;
        _accessRevision = _repository.GetAccessRevision();
        AccessChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void ChangePassword(string currentPassword, string newPassword)
    {
        RefreshAccess();
        var user = CurrentUser ?? throw new UserServiceException("User_ErrorNotFound");
        var authenticationData = _repository.GetAuthenticationData(user.LoginName);
        if (authenticationData is null ||
            !PasswordHasher.VerifyPassword(currentPassword, authenticationData.Hash, authenticationData.Salt))
        {
            throw new UserServiceException("User_ErrorCurrentPassword");
        }

        ValidatePassword(newPassword);
        var (hash, salt) = PasswordHasher.HashPassword(newPassword);
        _repository.UpdatePassword(user.Id, hash, salt);
        _currentUser = _repository.GetById(user.Id);
        _accessRevision = _repository.GetAccessRevision();
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public void AddUser(string loginName, string displayName, UserRole role, string password)
    {
        RefreshAccess();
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
        RefreshAccess();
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
            var mustChangePassword = currentUser.MustChangePassword;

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
                mustChangePassword = true;
            }

            _repository.UpdateUser(
                userId,
                normalizedLoginName,
                normalizedDisplayName,
                role,
                isEnabled,
                hash,
                salt,
                mustChangePassword);
        }

        if (_currentUserId == userId)
        {
            _currentUser = _repository.GetById(userId);
        }

        _permissionCache.Clear();
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DeleteUser(int userId)
    {
        RefreshAccess();
        lock (MutationLock)
        {
            var users = _repository.GetUsers();
            var target = users.FirstOrDefault(user => user.Id == userId)
                ?? throw new UserServiceException("User_ErrorNotFound");
            Require(CanManageRole(target.Role));
            ProtectLastDeveloper(target, target.Role, false);

            if (_currentUserId == userId)
            {
                throw new UserServiceException("User_ErrorCannotDeleteSelf");
            }

            if (users.Count <= 1)
            {
                throw new UserServiceException("User_ErrorLastUser");
            }

            _repository.DeleteUser(userId);
            if (_currentUserId == userId)
            {
                _currentUserId = null;
                _currentUser = null;
            }
        }

        _permissionCache.Clear();
        AccessChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureAccessFresh()
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _lastPassiveRefreshUtc < TimeSpan.FromMilliseconds(250))
        {
            return;
        }

        _lastPassiveRefreshUtc = now;
        RefreshAccess();
    }

    private IReadOnlyDictionary<string, bool> GetCachedRolePermissions(UserRole role)
    {
        if (_permissionCache.TryGetValue(role, out var cached))
        {
            return cached;
        }

        var grants = _repository.GetRolePermissions(role);
        var effective = PermissionCatalog.Features.ToDictionary(
            feature => feature.Key,
            feature => grants.TryGetValue(feature.Key, out var allowed)
                ? allowed
                : PermissionCatalog.DefaultAllowed(role, feature.Key));
        _permissionCache[role] = effective;
        return effective;
    }

    private static void Require(bool allowed)
    {
        if (!allowed)
        {
            throw new UserServiceException("Permission_Denied");
        }
    }

    private void ProtectLastDeveloper(UserAccount target, UserRole replacementRole, bool enabled)
    {
        if (target.Role == UserRole.Developer && target.IsEnabled &&
            (replacementRole != UserRole.Developer || !enabled) &&
            _repository.GetUsers().Count(user => user.Role == UserRole.Developer && user.IsEnabled) <= 1)
        {
            throw new UserServiceException("User_ErrorLastDeveloper");
        }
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

        if (!string.IsNullOrWhiteSpace(password))
        {
            ValidatePassword(password);
        }
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
        {
            throw new UserServiceException("User_ErrorPasswordLength");
        }
    }
}
