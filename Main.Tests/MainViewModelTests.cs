using Main.ViewModels;

namespace Main.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void Constructor_WithUsername_UsesUsernameForWelcomeMessage()
    {
        var viewModel = new MainViewModel("operator");

        Assert.Equal("operator", viewModel.Username);
        Assert.Equal("欢迎回来，operator", viewModel.WelcomeMessage);
    }
}
