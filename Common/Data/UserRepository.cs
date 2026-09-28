using Microsoft.Data.Sqlite;
using Common.Models;

namespace Common.Data;

public sealed class UserRepository
{
    private readonly string _connectionString;

    public UserRepository(string? connectionString = null)
    {
        _connectionString = connectionString ?? DatabaseInitializer.ConnectionString;
    }

    public IReadOnlyList<UserAccount> GetUsers()
    {
        var users = new List<UserAccount>();
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, LoginName, DisplayName, Role, IsEnabled, MustChangePassword
            FROM Users
            ORDER BY Id;
            """;

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            users.Add(ReadUser(reader));
        }

        return users;
    }

    public UserAccount? GetByLoginName(string loginName)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, LoginName, DisplayName, Role, IsEnabled, MustChangePassword
            FROM Users
            WHERE LoginName = $loginName COLLATE NOCASE
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$loginName", loginName);

        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public UserAccount? GetById(int userId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, LoginName, DisplayName, Role, IsEnabled, MustChangePassword
            FROM Users
            WHERE Id = $id
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", userId);

        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }
    public (string Hash, string Salt)? GetPassword(string loginName)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT PasswordHash, PasswordSalt
            FROM Users
            WHERE LoginName = $loginName COLLATE NOCASE
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$loginName", loginName);

        using var reader = command.ExecuteReader();
        return reader.Read()
            ? (reader.GetString(0), reader.GetString(1))
            : null;
    }

    public UserAuthenticationData? GetAuthenticationData(string loginName)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT PasswordHash, PasswordSalt, IsEnabled, FailedLoginCount, LockoutUntil
            FROM Users
            WHERE LoginName = $loginName COLLATE NOCASE
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$loginName", loginName);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        DateTimeOffset? lockoutUntil = null;
        if (!reader.IsDBNull(4) &&
            DateTimeOffset.TryParse(reader.GetString(4), null, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed))
        {
            lockoutUntil = parsed;
        }

        return new UserAuthenticationData(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetInt32(2) == 1,
            reader.GetInt32(3),
            lockoutUntil);
    }

    public void RecordLoginFailure(int userId, int failedLoginCount, DateTimeOffset? lockoutUntil)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Users
            SET FailedLoginCount = $failedLoginCount,
                LockoutUntil = $lockoutUntil
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", userId);
        command.Parameters.AddWithValue("$failedLoginCount", failedLoginCount);
        command.Parameters.AddWithValue("$lockoutUntil", lockoutUntil?.ToString("O") ?? (object)DBNull.Value);
        command.ExecuteNonQuery();
    }

    public void RecordLoginSuccess(int userId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Users
            SET FailedLoginCount = 0,
                LockoutUntil = NULL
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", userId);
        command.ExecuteNonQuery();
    }

    public void UpdatePassword(int userId, string passwordHash, string passwordSalt)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Users
            SET PasswordHash = $passwordHash,
                PasswordSalt = $passwordSalt,
                MustChangePassword = 0,
                FailedLoginCount = 0,
                LockoutUntil = NULL,
                UpdatedAt = $updatedAt
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", userId);
        command.Parameters.AddWithValue("$passwordHash", passwordHash);
        command.Parameters.AddWithValue("$passwordSalt", passwordSalt);
        command.Parameters.AddWithValue("$updatedAt", DateTime.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    public void AddUser(
        string loginName,
        string displayName,
        UserRole role,
        string passwordHash,
        string passwordSalt)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        var now = DateTime.UtcNow.ToString("O");
        command.CommandText = """
            INSERT INTO Users
                (LoginName, DisplayName, Role, PasswordHash, PasswordSalt, IsEnabled, MustChangePassword, FailedLoginCount, LockoutUntil, CreatedAt, UpdatedAt)
            VALUES
                ($loginName, $displayName, $role, $passwordHash, $passwordSalt, 1, 1, 0, NULL, $createdAt, $updatedAt);
            """;
        command.Parameters.AddWithValue("$loginName", loginName);
        command.Parameters.AddWithValue("$displayName", displayName);
        command.Parameters.AddWithValue("$role", role.ToString());
        command.Parameters.AddWithValue("$passwordHash", passwordHash);
        command.Parameters.AddWithValue("$passwordSalt", passwordSalt);
        command.Parameters.AddWithValue("$createdAt", now);
        command.Parameters.AddWithValue("$updatedAt", now);
        command.ExecuteNonQuery();
    }

    public void UpdateUser(
        int userId,
        string loginName,
        string displayName,
        UserRole role,
        bool isEnabled,
        string passwordHash,
        string passwordSalt,
        bool mustChangePassword)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Users
            SET LoginName = $loginName,
                DisplayName = $displayName,
                Role = $role,
                IsEnabled = $isEnabled,
                PasswordHash = $passwordHash,
                PasswordSalt = $passwordSalt,
                MustChangePassword = $mustChangePassword,
                FailedLoginCount = 0,
                LockoutUntil = NULL,
                UpdatedAt = $updatedAt
            WHERE Id = $id;
            """;
        command.Parameters.AddWithValue("$id", userId);
        command.Parameters.AddWithValue("$loginName", loginName);
        command.Parameters.AddWithValue("$displayName", displayName);
        command.Parameters.AddWithValue("$role", role.ToString());
        command.Parameters.AddWithValue("$isEnabled", isEnabled ? 1 : 0);
        command.Parameters.AddWithValue("$passwordHash", passwordHash);
        command.Parameters.AddWithValue("$passwordSalt", passwordSalt);
        command.Parameters.AddWithValue("$mustChangePassword", mustChangePassword ? 1 : 0);
        command.Parameters.AddWithValue("$updatedAt", DateTime.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    public void DeleteUser(int userId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Users WHERE Id = $id;";
        command.Parameters.AddWithValue("$id", userId);
        command.ExecuteNonQuery();
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    public IReadOnlyDictionary<string, bool> GetRolePermissions(UserRole role)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Permission, IsAllowed FROM RolePermissions WHERE Role = $role;";
        command.Parameters.AddWithValue("$role", role.ToString());
        using var reader = command.ExecuteReader();
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        while (reader.Read()) result[reader.GetString(0)] = reader.GetInt32(1) != 0;
        return result;
    }

    public long GetAccessRevision()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Version FROM AccessRevision WHERE Id = 1;";
        return Convert.ToInt64(command.ExecuteScalar());
    }

    public void SaveRolePermissions(UserRole role, IReadOnlyDictionary<string, bool> permissions)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        foreach (var (permission, allowed) in permissions)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO RolePermissions (Role, Permission, IsAllowed) VALUES ($role, $permission, $allowed)
                ON CONFLICT(Role, Permission) DO UPDATE SET IsAllowed = excluded.IsAllowed;
                """;
            command.Parameters.AddWithValue("$role", role.ToString());
            command.Parameters.AddWithValue("$permission", permission);
            command.Parameters.AddWithValue("$allowed", allowed ? 1 : 0);
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private static UserAccount ReadUser(SqliteDataReader reader)
    {
        var roleText = reader.GetString(3);
        var role = Enum.TryParse<UserRole>(roleText, ignoreCase: true, out var parsedRole)
            ? parsedRole
            : UserRole.Operator;

        return new UserAccount
        {
            Id = reader.GetInt32(0),
            LoginName = reader.GetString(1),
            DisplayName = reader.GetString(2),
            Role = role,
            IsEnabled = reader.GetInt32(4) == 1,
            MustChangePassword = reader.GetInt32(5) == 1
        };
    }
}
