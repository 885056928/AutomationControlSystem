using System.IO;
using Common.Data;
using Common.Models;
using Common.Services;
using Main.ViewModels;
using Pages.ViewModels;
using Pages.Views;

namespace Tests;

[Collection("User database")]
public sealed class PermissionManagementTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"permission-page-{Guid.NewGuid():N}.db");
    private readonly UserService _users;

    public PermissionManagementTests()
    {
        DatabaseInitializer.Initialize(_path);
        _users = new UserService(new UserRepository($"Data Source={_path};Pooling=False"));
    }

    [Theory]
    [InlineData("developer", 3)]
    [InlineData("admin", 2)]
    [InlineData("engineer", 0)]
    [InlineData("operator", 0)]
    public void RolePicker_OnlyContainsConfigurableRoles(string login, int count)
    {
        _users.Authenticate(login, "123456");
        using var vm = new PermissionManagementViewModel(_users);
        Assert.Equal(count, vm.Roles.Count);
        Assert.DoesNotContain(vm.Roles, role => role.Role == UserRole.Developer);
        if (login == "admin") Assert.DoesNotContain(vm.Roles, role => role.Role == UserRole.Administrator);
        if (count == 0) Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void Save_RequiresConfirmationAndPersistsAfterConfirmation()
    {
        _users.Authenticate("admin", "123456");
        using var vm = new PermissionManagementViewModel(_users);
        vm.SelectedRole = vm.Roles.Single(role => role.Role == UserRole.Operator);
        vm.Permissions.Single(item => item.Key == "AxisControl").IsAllowed = false;
        vm.ConfirmSaveCommand.Execute(null);
        Assert.True(_users.GetRolePermissions(UserRole.Operator)["AxisControl"]);
        vm.SaveCommand.Execute(null);
        Assert.True(vm.IsConfirming);
        vm.ConfirmSaveCommand.Execute(null);
        Assert.False(vm.HasChanges);
        Assert.False(_users.GetRolePermissions(UserRole.Operator)["AxisControl"]);
    }

    [Fact]
    public void Drafts_SurviveRoleSwitchAndBlockSessionExitUntilDiscarded()
    {
        _users.Authenticate("admin", "123456");
        using var main = new MainViewModel("admin", _users);
        var vm = main.PermissionManagement;
        vm.SelectedRole = vm.Roles.Single(role => role.Role == UserRole.Operator);
        vm.Permissions.Single(item => item.Key == "AxisControl").IsAllowed = false;
        vm.SelectedRole = vm.Roles.Single(role => role.Role == UserRole.Engineer);
        Assert.False(main.CanLeaveSession());
        vm.SelectedRole = vm.Roles.Single(role => role.Role == UserRole.Operator);
        Assert.False(vm.Permissions.Single(item => item.Key == "AxisControl").IsAllowed);
        vm.DiscardCommand.Execute(null);
        Assert.True(main.CanLeaveSession());
        Assert.True(_users.GetRolePermissions(UserRole.Operator)["AxisControl"]);
    }

    [Fact]
    public void Save_RejectsSameFeatureConflictAndPreservesDraft()
    {
        _users.Authenticate("admin", "123456");
        using var vm = new PermissionManagementViewModel(_users);
        vm.SelectedRole = vm.Roles.Single(role => role.Role == UserRole.Operator);
        vm.Permissions.Single(item => item.Key == "AxisControl").IsAllowed = false;
        _users.SaveRolePermissions(UserRole.Operator, new Dictionary<string, bool> { ["AxisControl"] = false });
        vm.SaveCommand.Execute(null);
        vm.ConfirmSaveCommand.Execute(null);
        Assert.True(vm.HasChanges);
        Assert.False(vm.IsConfirming);
    }

    [Fact]
    public void Administrator_UserEditorOnlyShowsLowerRolesAndUsers()
    {
        _users.Authenticate("admin", "123456");
        var vm = new UserManagementViewModel(_users, "admin");
        try
        {
            Assert.Equal(2, vm.RoleOptions.Count);
            Assert.All(vm.Users, user => Assert.Contains(user.Account.Role, new[] { UserRole.Engineer, UserRole.Operator }));
            Assert.DoesNotContain(vm.RoleOptions, role => role.Role is UserRole.Administrator or UserRole.Developer);
        }
        finally { vm.Dispose(); }
    }

    [Fact]
    public void ToolDemotion_RemovesAdministratorRoleAndInaccessibleDrafts()
    {
        _users.Authenticate("developer", "123456");
        var developer = _users.CurrentUser!;
        _users.AddUser("otherdev", "Other", UserRole.Developer, "123456");
        using var main = new MainViewModel("developer", _users);
        var vm = main.PermissionManagement;
        vm.SelectedRole = vm.Roles.Single(role => role.Role == UserRole.Administrator);
        vm.Permissions.Single(item => item.Key == "AxisControl").IsAllowed = false;
        // 外部维护工具仍可修改角色，Main 必须正确刷新权限并丢弃不可访问草稿。
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_path};Pooling=False"))
        {
            connection.Open();using var command = connection.CreateCommand();
            command.CommandText = "UPDATE Users SET Role='Administrator' WHERE Id=$id;";
            command.Parameters.AddWithValue("$id",developer.Id);command.ExecuteNonQuery();
        }
        _users.RefreshAccess();
        Assert.DoesNotContain(vm.Roles, role => role.Role == UserRole.Administrator);
        Assert.False(vm.HasAnyChanges);
    }

    [Fact]
    public async Task PermissionPage_CanRenderAtCompactSizeAndReachConfirmation()
    {
        _users.Authenticate("admin", "123456");
        await StaTestRunner.RunAsync(() =>
        {
            using var vm = new PermissionManagementViewModel(_users);
            var view = new PermissionManagementView { DataContext = vm };
            view.Measure(new System.Windows.Size(540, 420));
            view.Arrange(new System.Windows.Rect(0, 0, 540, 420));
            view.UpdateLayout();
            vm.Permissions.Single(item => item.Key == "AxisControl").IsAllowed = false;
            vm.SaveCommand.Execute(null);
            view.UpdateLayout();
            Assert.True(vm.IsConfirming);
            Assert.True(vm.ConfirmSaveCommand.CanExecute(null));
            vm.CancelSaveCommand.Execute(null);
            Assert.True(vm.HasChanges);
        });
    }

    [Fact]
    public async Task UserEditor_AccessRefreshPreservesRoleUnderTwoWayBinding()
    {
        _users.Authenticate("admin", "123456");
        await StaTestRunner.RunAsync(() =>
        {
            var vm = new UserManagementViewModel(_users, "admin");
            try
            {
                var combo = new System.Windows.Controls.ComboBox { DataContext = vm };
                combo.SetBinding(System.Windows.Controls.ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding("RoleOptions"));
                combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
                    new System.Windows.Data.Binding("SelectedRole") { Mode = System.Windows.Data.BindingMode.TwoWay });
                vm.SelectedRole = vm.RoleOptions.Single(option => option.Role == UserRole.Engineer);
                vm.RefreshAuthorization();
                Assert.Equal(UserRole.Engineer, vm.SelectedRole?.Role);
                Assert.Same(vm.SelectedRole, combo.SelectedItem);
            }
            finally { vm.Dispose(); }
        });
    }

    public void Dispose() => File.Delete(_path);
}
