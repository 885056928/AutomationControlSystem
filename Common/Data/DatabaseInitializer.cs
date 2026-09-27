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

        using var countCommand = connection.CreateCommand();
        countCommand.CommandText = "SELECT COUNT(*) FROM Users;";
        var count = Convert.ToInt32(countCommand.ExecuteScalar());
        if (count > 0)
        {
            return;
        }

        SeedInitialUsers(connection);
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
                    (LoginName, DisplayName, Role, PasswordHash, PasswordSalt, IsEnabled, CreatedAt, UpdatedAt)
                VALUES
                    ($loginName, $displayName, $role, $passwordHash, $passwordSalt, 1, $createdAt, $updatedAt);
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
