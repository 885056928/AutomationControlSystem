using System.IO;
using Common.Security;
using Microsoft.Data.Sqlite;

namespace Common.Data;

public static class DatabaseInitializer
{
    private const string CreateUsersTableSql = """
        CREATE TABLE IF NOT EXISTS Users
        (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            LoginName TEXT NOT NULL COLLATE NOCASE UNIQUE,
            DisplayName TEXT NOT NULL,
            Role TEXT NOT NULL,
            PasswordHash TEXT NOT NULL,
            PasswordSalt TEXT NOT NULL,
            IsEnabled INTEGER NOT NULL DEFAULT 1,
            MustChangePassword INTEGER NOT NULL DEFAULT 0,
            FailedLoginCount INTEGER NOT NULL DEFAULT 0,
            LockoutUntil TEXT NULL,
            CreatedAt TEXT NOT NULL,
            UpdatedAt TEXT NOT NULL
        );
        """;

    public static string DatabasePath { get; private set; } = string.Empty;

    public static string ConnectionString =>
        $"Data Source={DatabasePath};Mode=ReadWriteCreate;Cache=Shared;Pooling=False";

    public static void Initialize(string? databasePath = null)
    {
        if (!string.IsNullOrWhiteSpace(databasePath))
        {
            DatabasePath = databasePath;
            var customDirectory = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrWhiteSpace(customDirectory))
            {
                Directory.CreateDirectory(customDirectory);
            }
        }
        else
        {
            var dataDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AutomationControlSystem",
                "Data");
            Directory.CreateDirectory(dataDirectory);
            DatabasePath = Path.Combine(dataDirectory, "automation-control.db");
        }

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        using var createCommand = connection.CreateCommand();
        createCommand.CommandText = CreateUsersTableSql;
        createCommand.ExecuteNonQuery();

        EnsureUserSecurityColumns(connection);

        using var permissionSchema = connection.CreateCommand();
        permissionSchema.CommandText = """
            CREATE TABLE IF NOT EXISTS RolePermissions
            (Role TEXT NOT NULL, Permission TEXT NOT NULL, IsAllowed INTEGER NOT NULL,
             PRIMARY KEY (Role, Permission));
            CREATE TABLE IF NOT EXISTS SchemaMigrations (Name TEXT PRIMARY KEY);
            CREATE TABLE IF NOT EXISTS AccessRevision (Id INTEGER PRIMARY KEY CHECK(Id = 1), Version INTEGER NOT NULL);
            INSERT OR IGNORE INTO AccessRevision (Id, Version) VALUES (1, 0);
            CREATE TRIGGER IF NOT EXISTS UserAccessInserted AFTER INSERT ON Users BEGIN UPDATE AccessRevision SET Version = Version + 1 WHERE Id = 1; END;
            CREATE TRIGGER IF NOT EXISTS UserAccessUpdated AFTER UPDATE ON Users BEGIN UPDATE AccessRevision SET Version = Version + 1 WHERE Id = 1; END;
            CREATE TRIGGER IF NOT EXISTS UserAccessDeleted AFTER DELETE ON Users BEGIN UPDATE AccessRevision SET Version = Version + 1 WHERE Id = 1; END;
            CREATE TRIGGER IF NOT EXISTS RoleAccessInserted AFTER INSERT ON RolePermissions BEGIN UPDATE AccessRevision SET Version = Version + 1 WHERE Id = 1; END;
            CREATE TRIGGER IF NOT EXISTS RoleAccessUpdated AFTER UPDATE ON RolePermissions BEGIN UPDATE AccessRevision SET Version = Version + 1 WHERE Id = 1; END;
            CREATE TRIGGER IF NOT EXISTS RoleAccessDeleted AFTER DELETE ON RolePermissions BEGIN UPDATE AccessRevision SET Version = Version + 1 WHERE Id = 1; END;
            """;
        permissionSchema.ExecuteNonQuery();

        using var countCommand = connection.CreateCommand();
        countCommand.CommandText = "SELECT COUNT(*) FROM Users;";
        var count = Convert.ToInt32(countCommand.ExecuteScalar());
        if (count == 0)
        {
            SeedInitialUsers(connection);
        }

        EnsureDeveloper(connection);
    }

    private static void EnsureUserSecurityColumns(SqliteConnection connection)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(Users);";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                columns.Add(reader.GetString(1));
            }
        }

        EnsureColumn(connection, columns, "MustChangePassword", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumn(connection, columns, "FailedLoginCount", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumn(connection, columns, "LockoutUntil", "TEXT NULL");
    }

    private static void EnsureColumn(
        SqliteConnection connection,
        ISet<string> existingColumns,
        string columnName,
        string definition)
    {
        if (existingColumns.Contains(columnName))
        {
            return;
        }

        using var command = connection.CreateCommand();
        command.CommandText = $"ALTER TABLE Users ADD COLUMN {columnName} {definition};";
        command.ExecuteNonQuery();
        existingColumns.Add(columnName);
    }

    private static void EnsureDeveloper(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Name = 'DeveloperRole-v1';";
        if (Convert.ToInt32(command.ExecuteScalar()) > 0)
        {
            return;
        }

        // One-time migration: never reset existing passwords or elevate an existing account.
        command.CommandText = "SELECT COUNT(*) FROM Users WHERE Role = 'Developer' COLLATE NOCASE AND IsEnabled = 1;";
        if (Convert.ToInt32(command.ExecuteScalar()) == 0)
        {
            var loginName = "developer";
            for (var suffix = 1; ; suffix++)
            {
                command.CommandText = "SELECT COUNT(*) FROM Users WHERE LoginName = $loginName COLLATE NOCASE;";
                command.Parameters.Clear();
                command.Parameters.AddWithValue("$loginName", loginName);
                if (Convert.ToInt32(command.ExecuteScalar()) == 0) break;
                loginName = $"developer{suffix}";
            }

            var (hash, salt) = PasswordHasher.HashPassword("123456");
            command.CommandText = """
                INSERT INTO Users
                    (LoginName, DisplayName, Role, PasswordHash, PasswordSalt, IsEnabled,
                     MustChangePassword, FailedLoginCount, LockoutUntil, CreatedAt, UpdatedAt)
                VALUES
                    ($loginName, '开发者', 'Developer', $hash, $salt, 1, 1, 0, NULL, $now, $now);
                """;
            command.Parameters.AddWithValue("$hash", hash);
            command.Parameters.AddWithValue("$salt", salt);
            command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
            command.ExecuteNonQuery();
        }

        command.Parameters.Clear();
        command.CommandText = "INSERT INTO SchemaMigrations (Name) VALUES ('DeveloperRole-v1');";
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void SeedInitialUsers(SqliteConnection connection)
    {
        var users = new[]
        {
            (LoginName: "admin", DisplayName: "管理员", Role: "Administrator"),
            (LoginName: "engineer", DisplayName: "工程师", Role: "Engineer"),
            (LoginName: "operator", DisplayName: "操作员", Role: "Operator")
        };

        foreach (var user in users)
        {
            var (hash, salt) = PasswordHasher.HashPassword("123456");
            using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO Users
                    (LoginName, DisplayName, Role, PasswordHash, PasswordSalt, IsEnabled,
                     MustChangePassword, FailedLoginCount, LockoutUntil, CreatedAt, UpdatedAt)
                VALUES
                    ($loginName, $displayName, $role, $passwordHash, $passwordSalt, 1, 1, 0, NULL,
                     $createdAt, $updatedAt);
                """;
            command.Parameters.AddWithValue("$loginName", user.LoginName);
            command.Parameters.AddWithValue("$displayName", user.DisplayName);
            command.Parameters.AddWithValue("$role", user.Role);
            command.Parameters.AddWithValue("$passwordHash", hash);
            command.Parameters.AddWithValue("$passwordSalt", salt);
            command.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("O"));
            command.Parameters.AddWithValue("$updatedAt", DateTime.UtcNow.ToString("O"));
            command.ExecuteNonQuery();
        }
    }
}
