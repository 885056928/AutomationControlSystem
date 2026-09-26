using Main.Services;
using Main.ViewModels;

namespace Main.Tests;

public sealed class LoginViewModelTests
{
    [Fact]
    public void LoginCommand_WithValidCredentials_RaisesLoginSucceeded()
    {
        var viewModel = new LoginViewModel(new AuthenticationService())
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
        var viewModel = new LoginViewModel(new AuthenticationService())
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
        var viewModel = new LoginViewModel(new AuthenticationService())
        {
            Username = " ",
            Password = string.Empty
        };

        viewModel.LoginCommand.Execute(null);

        Assert.Equal("请输入用户名和密码。", viewModel.ErrorMessage);
    }
}
