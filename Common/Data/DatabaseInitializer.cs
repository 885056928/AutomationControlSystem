using System.IO;
using Common.Security;
using Microsoft.Data.Sqlite;

namespace Common.Data;

public static class DatabaseInitializer
{
    /// <summary>用户表的首次建表语句；旧库中的失效认证字段在初始化时清理。</summary>
    private const string CreateUsersTableSql = """
        CREATE TABLE IF NOT EXISTS Users
        (
            -- 用户自增主键，用于唯一定位账号。
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            -- 登录名，不区分大小写且必须唯一。
            LoginName TEXT NOT NULL COLLATE NOCASE UNIQUE,
            -- 界面显示的用户名称。
            DisplayName TEXT NOT NULL,
            -- 角色名称，对应 UserRole 枚举。
            Role TEXT NOT NULL,
            -- 加盐后的密码哈希，不保存明文密码。
            PasswordHash TEXT NOT NULL,
            -- 生成密码哈希时使用的随机盐。
            PasswordSalt TEXT NOT NULL,
            -- 账号是否启用：1 为启用，0 为禁用。
            IsEnabled INTEGER NOT NULL DEFAULT 1,
            -- 账号创建时间，使用 UTC 的往返格式。
            CreatedAt TEXT NOT NULL,
            -- 账号最后更新时间，使用 UTC 的往返格式。
            UpdatedAt TEXT NOT NULL
        );
        """;

    /// <summary>当前数据库文件路径；默认使用程序目录下的 Sqlite.db，初始化后确定。</summary>
    public static string DatabasePath { get; private set; } = string.Empty;

    /// <summary>当前数据库连接配置；允许创建缺失文件，禁用池化以确保连接及时释放。</summary>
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
            // 使用程序所在目录，避免启动工作目录不同导致数据库位置变化。
            DatabasePath = Path.Combine(AppContext.BaseDirectory, "Sqlite.db");
        }

        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();

        using var createCommand = connection.CreateCommand();
        createCommand.CommandText = CreateUsersTableSql;
        createCommand.ExecuteNonQuery();

        RemoveObsoleteUserColumns(connection);

        using var permissionSchema = connection.CreateCommand();
        permissionSchema.CommandText = """
            CREATE TABLE IF NOT EXISTS RolePermissions
            (
                -- 配置功能权限的角色名称。
                Role TEXT NOT NULL,
                -- 功能权限键，与权限目录保持一致。
                Permission TEXT NOT NULL,
                -- 是否允许该角色使用功能：1 为允许，0 为禁止。
                IsAllowed INTEGER NOT NULL,
                PRIMARY KEY (Role, Permission)
            );
            CREATE TABLE IF NOT EXISTS AccessRevision
            (
                -- 固定为 1 的单行主键，集中保存权限变更版本。
                Id INTEGER PRIMARY KEY CHECK(Id = 1),
                -- 用户或角色权限发生变化时递增，供界面发现外部变更。
                Version INTEGER NOT NULL
            );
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

        // 不再依赖迁移标记；删除旧表，保留用户和权限数据。
        using var removeMigrationTable = connection.CreateCommand();
        removeMigrationTable.CommandText = "DROP TABLE IF EXISTS SchemaMigrations;";
        removeMigrationTable.ExecuteNonQuery();
    }

    private static void RemoveObsoleteUserColumns(SqliteConnection connection)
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

        // 强制改密和失败锁定功能已移除；只删除相关字段，保留账号、密码和权限数据。
        foreach (var columnName in new[] { "MustChangePassword", "FailedLoginCount", "LockoutUntil" })
        {
            if (!columns.Contains(columnName)) continue;
            using var removeColumn = connection.CreateCommand();
            removeColumn.CommandText = $"ALTER TABLE Users DROP COLUMN {columnName};";
            removeColumn.ExecuteNonQuery();
        }
    }

    private static void EnsureDeveloper(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // 已有开发者（包括被 Tool 禁用的账号）不重新创建或重置密码。
        command.CommandText = "SELECT COUNT(*) FROM Users WHERE Role = 'Developer' COLLATE NOCASE;";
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
                     CreatedAt, UpdatedAt)
                VALUES
                    ($loginName, '开发者', 'Developer', $hash, $salt, 1, $now, $now);
                """;
            command.Parameters.AddWithValue("$hash", hash);
            command.Parameters.AddWithValue("$salt", salt);
            command.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
            command.ExecuteNonQuery();
        }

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
                     CreatedAt, UpdatedAt)
                VALUES
                    ($loginName, $displayName, $role, $passwordHash, $passwordSalt, 1,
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
