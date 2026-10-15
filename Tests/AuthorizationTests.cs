using Common.Data;
using Common.Models;
using Common.Services;
using System.IO;
using Main.ViewModels;
using Microsoft.Data.Sqlite;

namespace Tests;

[Collection("User database")]
public sealed class AuthorizationTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"authorization-{Guid.NewGuid():N}.db");
    private readonly UserService _service;

    public AuthorizationTests()
    {
        DatabaseInitializer.Initialize(_path);
        _service = new UserService(new UserRepository($"Data Source={_path};Pooling=False"));
    }

    [Fact]
    public void Initialization_CreatesDeveloperOnceWithoutResettingExistingUsers()
    {
        Assert.True(_service.Authenticate("developer", "123456"));
        DatabaseInitializer.Initialize(_path);
        Assert.Single(_service.GetUsers(), user => user.LoginName == "developer");
        Assert.True(_service.Authenticate("admin", "123456"));
    }

    [Fact]
    public void LegacyDatabase_UpgradesWithoutPromotingExistingDeveloperNamedUser()
    {
        var legacyPath = Path.Combine(Path.GetTempPath(), $"legacy-users-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={legacyPath};Pooling=False";
        try
        {
            using (var connection = new SqliteConnection(connectionString))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE Users (Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        LoginName TEXT NOT NULL COLLATE NOCASE UNIQUE, DisplayName TEXT NOT NULL,
                        Role TEXT NOT NULL, PasswordHash TEXT NOT NULL, PasswordSalt TEXT NOT NULL,
                        IsEnabled INTEGER NOT NULL DEFAULT 1,
                        MustChangePassword INTEGER NOT NULL DEFAULT 0,
                        FailedLoginCount INTEGER NOT NULL DEFAULT 0,
                        LockoutUntil TEXT NULL,
                        CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL);
                    """;
                command.ExecuteNonQuery();
            }
            var repo = new UserRepository(connectionString);
            var (hash, salt) = Common.Security.PasswordHasher.HashPassword("existing-password");
            repo.AddUser("developer", "Existing operator", UserRole.Operator, hash, salt);
            DatabaseInitializer.Initialize(legacyPath);
            var upgraded = new UserService(repo);
            Assert.True(upgraded.Authenticate("developer", "existing-password"));
            Assert.Equal(UserRole.Operator, upgraded.CurrentUser!.Role);
            Assert.True(upgraded.Authenticate("developer1", "123456"));
            Assert.Equal(UserRole.Developer, upgraded.CurrentUser!.Role);
            upgraded.AddUser("replacement", "Replacement", UserRole.Developer, "123456");
            var oldId = upgraded.CurrentUser.Id;
            upgraded.Authenticate("replacement", "123456");
            upgraded.DeleteUser(oldId);
            DatabaseInitializer.Initialize(legacyPath);
            Assert.DoesNotContain(upgraded.GetUsers(), user => user.LoginName == "developer1");
        }
        finally { File.Delete(legacyPath); }
    }

    [Theory]
    [InlineData("engineer")]
    [InlineData("operator")]
    public void LowerRoles_CannotChangeTheirOwnPassword(string login)
    {
        Assert.True(_service.Authenticate(login, "123456"));
        var user = _service.CurrentUser!;
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(user.Id, user.LoginName, user.DisplayName, user.Role, true, "newpass"));
        Assert.True(_service.Authenticate(login, "123456"));
        Assert.False(_service.Authenticate(login, "newpass"));
    }

    [Fact]
    public void Initializer_RemovesObsoleteSchemaAndPreservesToolPasswordAndDisabledDeveloper()
    {
        var developer = _service.GetUsers().Single(user => user.Role == UserRole.Developer);
        var (hash, salt) = Common.Security.PasswordHasher.HashPassword("toolpass");
        using (var connection = new SqliteConnection($"Data Source={_path};Pooling=False"))
        {
            connection.Open();using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE SchemaMigrations(Name TEXT PRIMARY KEY); ALTER TABLE Users ADD COLUMN MustChangePassword INTEGER DEFAULT 1; ALTER TABLE Users ADD COLUMN FailedLoginCount INTEGER DEFAULT 5; ALTER TABLE Users ADD COLUMN LockoutUntil TEXT; UPDATE Users SET PasswordHash=$hash,PasswordSalt=$salt,IsEnabled=0 WHERE Id=$id;";
            command.Parameters.AddWithValue("$hash", hash);command.Parameters.AddWithValue("$salt", salt);command.Parameters.AddWithValue("$id", developer.Id);command.ExecuteNonQuery();
        }
        DatabaseInitializer.Initialize(_path);
        Assert.Single(_service.GetUsers(), user => user.Role == UserRole.Developer);
        var data = new UserRepository($"Data Source={_path};Pooling=False").GetAuthenticationData(developer.LoginName)!;
        Assert.False(data.IsEnabled);
        Assert.True(Common.Security.PasswordHasher.VerifyPassword("toolpass", data.Hash, data.Salt));
        using var check = new SqliteConnection($"Data Source={_path};Pooling=False");check.Open();using var query = check.CreateCommand();
        query.CommandText = "SELECT COUNT(*) FROM sqlite_schema WHERE name='SchemaMigrations';";Assert.Equal(0L, query.ExecuteScalar());
        query.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Users') WHERE name IN ('MustChangePassword','FailedLoginCount','LockoutUntil');";Assert.Equal(0L, query.ExecuteScalar());
    }

    [Fact]
    public void AnonymousUser_CannotCreateAccounts()
    {
        Assert.Throws<UserServiceException>(() => _service.AddUser("intruder", "Intruder", UserRole.Administrator, "123456"));
        Assert.DoesNotContain(_service.GetUsers(), user => user.LoginName == "intruder");
    }

    [Theory]
    [InlineData("operator")]
    [InlineData("engineer")]
    public void LowerRoles_CannotCreateAccounts(string actor)
    {
        Assert.True(_service.Authenticate(actor, "123456"));
        Assert.Throws<UserServiceException>(() => _service.AddUser("intruder", "Intruder", UserRole.Administrator, "123456"));
    }

    [Fact]
    public void Administrator_CannotCreateOrModifyAdministrator()
    {
        Assert.True(_service.Authenticate("admin", "123456"));
        var admin = _service.GetUsers().Single(user => user.LoginName == "admin");
        Assert.Throws<UserServiceException>(() => _service.AddUser("admin2", "Admin 2", UserRole.Administrator, "123456"));
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(admin.Id, "admin", "Changed", UserRole.Administrator, true, null));
    }

    [Theory]
    [InlineData("developer", "Administrator", true)]
    [InlineData("developer", "Engineer", true)]
    [InlineData("developer", "Operator", true)]
    [InlineData("developer", "Developer", false)]
    [InlineData("admin", "Engineer", true)]
    [InlineData("admin", "Operator", true)]
    [InlineData("admin", "Administrator", false)]
    [InlineData("admin", "Developer", false)]
    [InlineData("engineer", "Operator", false)]
    [InlineData("operator", "Operator", false)]
    public void PermissionDelegation_EnforcesHierarchy(string actor, string targetRole, bool expected)
    {
        Assert.True(_service.Authenticate(actor, "123456"));
        var role = Enum.Parse<UserRole>(targetRole);
        Assert.Equal(expected, _service.CanConfigureRole(role));
        if (expected) _service.SaveRolePermissions(role, new Dictionary<string, bool> { ["AxisControl"] = false });
        else Assert.Throws<UserServiceException>(() => _service.SaveRolePermissions(role, new Dictionary<string, bool> { ["AxisControl"] = false }));
    }

    [Fact]
    public void RolePermissions_PersistAcrossSessionsAndServices()
    {
        _service.Authenticate("admin", "123456");
        _service.SaveRolePermissions(UserRole.Operator, new Dictionary<string, bool> { ["AxisControl"] = false });
        var restarted = new UserService(new UserRepository($"Data Source={_path};Pooling=False"));
        restarted.Authenticate("operator", "123456");
        Assert.False(restarted.HasPermission("AxisControl"));
        Assert.True(restarted.HasPermission("ProductInfo"));
        Assert.True(restarted.HasPermission("EmergencyStop"));
    }

    [Fact]
    public void Administrator_CannotGrantFeatureRevokedByDeveloper()
    {
        _service.Authenticate("developer", "123456");
        _service.SaveRolePermissions(UserRole.Administrator, new Dictionary<string, bool> { ["AxisControl"] = false });
        _service.SaveRolePermissions(UserRole.Operator, new Dictionary<string, bool> { ["AxisControl"] = false });
        _service.Authenticate("admin", "123456");
        Assert.Throws<UserServiceException>(() => _service.SaveRolePermissions(UserRole.Operator,
            new Dictionary<string, bool> { ["AxisControl"] = true }));
    }

    [Fact]
    public void UnknownOrAdministrativeGrants_CannotBypassFixedHierarchy()
    {
        _service.Authenticate("developer", "123456");
        Assert.Throws<UserServiceException>(() => _service.SaveRolePermissions(UserRole.Operator,
            new Dictionary<string, bool> { ["PermissionManagement"] = true }));
        Assert.False(_service.HasPermission("UnknownFeature"));
        _service.Authenticate("operator", "123456");
        Assert.False(_service.HasPermission("UserManagement"));
        Assert.False(_service.HasPermission("PermissionManagement"));
    }

    [Fact]
    public void Developer_CanManageOtherDevelopersButCannotRemoveLastEnabledDeveloper()
    {
        _service.Authenticate("developer", "123456");
        var developer = _service.GetUsers().Single(user => user.LoginName == "developer");
        var role = developer.Role;
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(developer.Id, developer.LoginName, developer.DisplayName, role, true, "newpass"));
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(developer.Id, developer.LoginName, developer.DisplayName, UserRole.Operator, true, null));
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(developer.Id, developer.LoginName, developer.DisplayName, role, false, null));
        _service.AddUser("developer2", "Developer 2", role, "abcdef");
        var other = _service.GetUsers().Single(user => user.LoginName == "developer2");
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(developer.Id, developer.LoginName, developer.DisplayName, UserRole.Operator, true, null));
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(other.Id, other.LoginName, other.DisplayName, UserRole.Operator, true, null));
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(other.Id, other.LoginName, "Renamed", role, true, "newpass"));
        _service.UpdateUser(other.Id, other.LoginName, "Renamed", role, true, null);
        _service.DeleteUser(other.Id);
        Assert.DoesNotContain(_service.GetUsers(), user => user.Id == other.Id);
    }

    [Fact]
    public void Administrator_CannotPromoteLowerRoleOrModifyDeveloper()
    {
        _service.Authenticate("admin", "123456");
        var developer = _service.GetUsers().Single(user => user.LoginName == "developer");
        var engineer = _service.GetUsers().Single(user => user.LoginName == "engineer");
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(engineer.Id, engineer.LoginName, engineer.DisplayName, developer.Role, true, null));
        Assert.Throws<UserServiceException>(() => _service.UpdateUser(developer.Id, developer.LoginName, developer.DisplayName, UserRole.Operator, false, "hijack"));
        Assert.Throws<UserServiceException>(() => _service.DeleteUser(developer.Id));
    }

    [Fact]
    public void SignOutAndDisabledSession_DenyFurtherWrites()
    {
        _service.Authenticate("admin", "123456");
        _service.SignOut();
        Assert.False(_service.HasPermission("ProductInfo"));
        Assert.Throws<UserServiceException>(() => _service.AddUser("newuser", "New", UserRole.Operator, "123456"));
        _service.Authenticate("admin", "123456");
        var developerSession = new UserService(new UserRepository($"Data Source={_path};Pooling=False"));
        developerSession.Authenticate("developer", "123456");
        var admin = developerSession.GetUsers().Single(user => user.LoginName == "admin");
        developerSession.UpdateUser(admin.Id, admin.LoginName, admin.DisplayName, admin.Role, false, null);
        Assert.Throws<UserServiceException>(() => _service.SaveRolePermissions(UserRole.Operator, new Dictionary<string, bool> { ["Start"] = true }));
    }

    [Theory]
    [InlineData("operator", false)]
    [InlineData("engineer", false)]
    [InlineData("admin", true)]
    [InlineData("developer", true)]
    public void MainNavigation_OnlyManagementRolesSeePermissionPage(string actor, bool visible)
    {
        _service.Authenticate(actor, "123456");
        using var vm = new MainViewModel(actor, _service);
        var pages = vm.MenuItems.SelectMany(menu => menu.SubMenuItems).Select(page => page.PageKey).ToList();
        Assert.Equal(visible, pages.Contains("PermissionManagement"));
        Assert.Equal(visible, pages.Contains("UserManagement"));
    }

    [Fact]
    public void MainNavigation_HidesRevokedFeatureAndRejectsDirectSelection()
    {
        _service.Authenticate("admin", "123456");
        _service.SaveRolePermissions(UserRole.Operator, new Dictionary<string, bool> { ["AxisControl"] = false, ["Start"] = false });
        _service.Authenticate("operator", "123456");
        using var vm = new MainViewModel("operator", _service);
        Assert.DoesNotContain(vm.MenuItems.SelectMany(menu => menu.SubMenuItems), page => page.PageKey == "AxisControl");
        vm.SelectedSubMenuItem = new SubMenuItemViewModel("axis", "axis", "AxisControl");
        Assert.NotEqual("AxisControl", vm.SelectedSubMenuItem?.PageKey);
        Assert.False(vm.SpecialActionCommand.CanExecute("Start"));
        Assert.True(vm.SpecialActionCommand.CanExecute("EmergencyStop"));
    }

    [Fact]
    public void ExternalPermissionChange_RefreshesNavigationAndDisabledSessionExits()
    {
        _service.Authenticate("operator", "123456");
        using var main = new MainViewModel("operator", _service);
        var other = new UserService(new UserRepository($"Data Source={_path};Pooling=False"));
        other.Authenticate("admin", "123456");
        other.SaveRolePermissions(UserRole.Operator, new Dictionary<string, bool> { ["AxisControl"] = false });
        _service.RefreshAccess();
        Assert.DoesNotContain(main.MenuItems.SelectMany(menu => menu.SubMenuItems), page => page.PageKey == "AxisControl");
        var exited = false;
        main.ReloginRequested += (_, _) => exited = true;
        var account = other.GetUsers().Single(user => user.LoginName == "operator");
        other.UpdateUser(account.Id, account.LoginName, account.DisplayName, account.Role, false, null);
        _service.RefreshAccess();
        Assert.True(exited);
        Assert.Empty(main.MenuItems);
    }

    [Fact]
    public void OpenParameterViewModels_RejectRefreshAfterPermissionRevocation()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"permission-parameters-{Guid.NewGuid():N}");
        try
        {
            _service.Authenticate("operator", "123456");
            using var device = new BasicConfig.ViewModels.DeviceParametersViewModel(new BasicConfig.Services.BasicConfigService(Path.Combine(directory, "device.json")), _service);
            using var recipe = new RecipeConfig.ViewModels.RecipeParametersViewModel(new RecipeConfig.Services.RecipeConfigService(Path.Combine(directory, "recipe.json")), _service);
            Assert.NotEmpty(device.Parameters);
            Assert.NotEmpty(recipe.Recipes);
            var other = new UserService(new UserRepository($"Data Source={_path};Pooling=False"));
            other.Authenticate("admin", "123456");
            other.SaveRolePermissions(UserRole.Operator, new Dictionary<string, bool> { ["DeviceParametersView"] = false, ["RecipeParametersView"] = false });
            device.RefreshCommand.Execute(null);
            recipe.RefreshCommand.Execute(null);
            Assert.Empty(device.Parameters);
            Assert.Empty(recipe.Recipes);
            Assert.Null(recipe.SelectedRecipe);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void Operator_CanViewParametersButCannotEditByDefault()
    {
        _service.Authenticate("operator", "123456");

        Assert.True(_service.HasPermission("DeviceParametersView"));
        Assert.True(_service.HasPermission("RecipeParametersView"));
        Assert.False(_service.HasPermission("DeviceParameters"));
        Assert.False(_service.HasPermission("RecipeParameters"));
        Assert.False(_service.HasPermission("Start"));
        Assert.False(_service.HasPermission("Reset"));
    }
    public void Dispose() => File.Delete(_path);
}
