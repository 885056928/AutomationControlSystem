using Common.Services;
using Main.ViewModels;

namespace Tests;

public sealed class LoginViewModelTests
{
    [Fact]
    public void StartupFailure_ShowsAlarmAndBlocksRepeatedAuthentication()
    {
        var users = new FakeUserService();
        users.SignOut();
        var vm = new LoginViewModel(users) { Username = "admin", Password = "123456" };
        vm.ShowConfigurationError("返回码 291：YKCat2服务未注册");
        Assert.Contains("291", vm.ErrorMessage);
        Assert.False(vm.LoginCommand.CanExecute(null));
        vm.LoginCommand.Execute(null);
        Assert.Null(users.CurrentUser);
        Assert.True(vm.IsStartupAlarmOpen);
        vm.CloseStartupAlarmCommand.Execute(null);
        Assert.False(vm.IsStartupAlarmOpen);
        Assert.True(vm.LoginCommand.CanExecute(null));
        Assert.Contains("291", vm.ErrorMessage);
        vm.LoginCommand.Execute(null);
        Assert.Equal("admin", users.CurrentUser?.LoginName);
    }

    [Fact]
    public void InitializingMain_DisablesLoginAndRejectsDirectRepeatedAuthentication()
    {
        var users = new FakeUserService();
        users.SignOut();
        var vm = new LoginViewModel(users) { Username = "admin", Password = "123456", IsInitializing = true };
        var successes = 0;
        vm.LoginSucceeded += (_, _) => successes++;
        Assert.False(vm.LoginCommand.CanExecute(null));
        vm.LoginCommand.Execute(null);
        Assert.Null(users.CurrentUser);
        Assert.Equal(0, successes);
        vm.IsInitializing = false;
        Assert.True(vm.LoginCommand.CanExecute(null));
        vm.LoginCommand.Execute(null);
        Assert.Equal(1, successes);
    }

    [Fact]
    public void LoginCommand_WithValidCredentials_RaisesLoginSucceeded()
    {
        var viewModel = new LoginViewModel(new FakeUserService())
        {
            Username = "admin",
            Password = "123456"
        };

        LoginSucceededEventArgs? result = null;
        viewModel.LoginSucceeded += (_, eventArgs) => result = eventArgs;

        viewModel.LoginCommand.Execute(null);

        Assert.NotNull(result);
        Assert.Equal("admin", result.Username);
        Assert.Empty(viewModel.ErrorMessage);
    }

    [Fact]
    public void LoginCommand_WithInvalidCredentials_ShowsGenericErrorAndClearsPassword()
    {
        var viewModel = new LoginViewModel(new FakeUserService())
        {
            Username = "admin",
            Password = "wrong-password"
        };

        LoginSucceededEventArgs? result = null;
        viewModel.LoginSucceeded += (_, eventArgs) => result = eventArgs;

        viewModel.LoginCommand.Execute(null);

        Assert.Null(result);
        Assert.Equal("用户名或密码不正确。", viewModel.ErrorMessage);
        Assert.Equal("admin", viewModel.Username);
        Assert.Empty(viewModel.Password);
    }

    [Fact]
    public void LoginCommand_WithMissingCredentials_ShowsRequiredError()
    {
        var viewModel = new LoginViewModel(new FakeUserService())
        {
            Username = " ",
            Password = string.Empty
        };

        viewModel.LoginCommand.Execute(null);

        Assert.Equal("请输入用户名和密码。", viewModel.ErrorMessage);
    }
}
