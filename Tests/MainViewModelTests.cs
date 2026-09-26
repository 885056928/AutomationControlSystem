using Main.ViewModels;

namespace Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void Constructor_WithUsername_UsesUsernameForWelcomeMessage()
    {
        using var viewModel = new MainViewModel("operator");

        Assert.Equal("operator", viewModel.Username);
        Assert.Equal("欢迎回来，operator", viewModel.WelcomeMessage);
        Assert.Equal(4, viewModel.MenuItems.Count);
        Assert.Same(viewModel.MenuItems[0], viewModel.SelectedMenuItem);
    }
}
