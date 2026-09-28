using System.IO;
using Common.Data;
using Common.Models;
using Common.Services;
using Common.Security;
using Microsoft.Data.Sqlite;

namespace Tests;

[Collection("User database")]
public sealed class UserServiceTests
{
    [Fact]
    public void DatabaseInitialization_SeedsInitialUsersAndAuthenticates()
    {
        var databasePath = CreateDatabasePath();

        try
        {
            DatabaseInitializer.Initialize(databasePath);
            var service = new UserService(new UserRepository());

            var users = service.GetUsers();

            Assert.Equal(4, users.Count);
            Assert.Contains(users, user => user.LoginName == "admin" && user.Role == UserRole.Administrator);
            Assert.Contains(users, user => user.LoginName == "engineer" && user.Role == UserRole.Engineer);
            Assert.Contains(users, user => user.LoginName == "operator" && user.Role == UserRole.Operator);
            Assert.True(service.Authenticate("admin", "123456"));
            Assert.False(service.Authenticate("admin", "wrong-password"));
        }
        finally
        {
            DeleteDatabase(databasePath);
        }
    }

    [Fact]
    public void UserService_AddUpdateDelete_PersistsChanges()
    {
        var databasePath = CreateDatabasePath();

        try
        {
            DatabaseInitializer.Initialize(databasePath);
            var service = new UserService(new UserRepository());

            Assert.True(service.Authenticate("admin", "123456"));
            service.AddUser("tester", "测试员", UserRole.Engineer, "abcdef");
            var addedUser = service.GetUsers().Single(user => user.LoginName == "tester");
            Assert.True(service.Authenticate("tester", "abcdef"));
            Assert.True(service.Authenticate("admin", "123456"));

            service.UpdateUser(
                addedUser.Id,
                "tester",
                "测试工程师",
                UserRole.Operator,
                isEnabled: false,
                newPassword: "ghijkl");

            var updatedUser = service.GetUsers().Single(user => user.Id == addedUser.Id);
            Assert.Equal("测试工程师", updatedUser.DisplayName);
            Assert.Equal(UserRole.Operator, updatedUser.Role);
            Assert.False(updatedUser.IsEnabled);
            Assert.False(service.Authenticate("tester", "abcdef"));
            Assert.False(service.Authenticate("tester", "ghijkl"));
            Assert.True(service.Authenticate("admin", "123456"));

            service.UpdateUser(
                addedUser.Id,
                "tester",
                "测试工程师",
                UserRole.Operator,
                isEnabled: true,
                newPassword: null);

            Assert.True(service.Authenticate("tester", "ghijkl"));
            Assert.True(service.Authenticate("admin", "123456"));

            service.DeleteUser(addedUser.Id);
            Assert.DoesNotContain(service.GetUsers(), user => user.Id == addedUser.Id);
        }
        finally
        {
            DeleteDatabase(databasePath);
        }
    }

    [Fact]
    public void UserService_ChangePassword_ClearsMustChangeFlag()
    {
        var databasePath = CreateDatabasePath();

        try
        {
            DatabaseInitializer.Initialize(databasePath);
            var service = new UserService(new UserRepository());
            Assert.True(service.Authenticate("admin", "123456"));
            Assert.True(service.CurrentUser!.MustChangePassword);

            service.ChangePassword("123456", "newpass");

            Assert.False(service.CurrentUser!.MustChangePassword);
            Assert.False(service.Authenticate("admin", "123456"));
            Assert.True(service.Authenticate("admin", "newpass"));
        }
        finally
        {
            DeleteDatabase(databasePath);
        }
    }

    [Fact]
    public void UserService_LocksAccountAfterRepeatedFailures()
    {
        var databasePath = CreateDatabasePath();

        try
        {
            DatabaseInitializer.Initialize(databasePath);
            var service = new UserService(new UserRepository());

            for (var attempt = 0; attempt < 5; attempt++)
            {
                Assert.False(service.Authenticate("operator", "wrong-password"));
            }

            Assert.False(service.Authenticate("operator", "123456"));
        }
        finally
        {
            DeleteDatabase(databasePath);
        }
    }

    [Fact]
    public void PasswordHasher_CorruptStoredHashReturnsFalse()
    {
        Assert.False(PasswordHasher.VerifyPassword("password", "not-base64", "also-not-base64"));
    }

    private static string CreateDatabasePath()
    {
        return Path.Combine(Path.GetTempPath(), $"automation-control-tests-{Guid.NewGuid():N}.db");
    }

    private static void DeleteDatabase(string databasePath)
    {
        if (File.Exists(databasePath))
        {
            File.Delete(databasePath);
        }
    }
}
