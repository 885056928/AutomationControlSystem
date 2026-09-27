using Main.ViewModels;

namespace Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void Constructor_WithUsername_UsesUsernameForWelcomeMessage()
    {
        using var viewModel = new MainViewModel("operator", new FakeUserService());

        Assert.Equal("operator", viewModel.Username);
        Assert.Equal("欢迎回来，operator", viewModel.WelcomeMessage);
        Assert.Equal(5, viewModel.MenuItems.Count);
        Assert.Same(viewModel.MenuItems[0], viewModel.SelectedMenuItem);
        Assert.Contains(viewModel.MenuItems, item => item.TitleKey == "Menu_UserManagement");
    }

    [Fact]
    public void ReloginCommand_RaisesReloginRequested()
    {
        using var viewModel = new MainViewModel("operator", new FakeUserService());
        var raised = false;
        viewModel.ReloginRequested += (_, _) => raised = true;

        viewModel.ReloginCommand.Execute(null);

        Assert.True(raised);
    }

    [Fact]
    public void SelectingPrimaryMenu_UpdatesSecondaryMenuSelection()
    {
        using var viewModel = new MainViewModel("operator", new FakeUserService());

        var equipmentMenu = viewModel.MenuItems.Single(item => item.TitleKey == "Menu_Equipment");
        viewModel.SelectedMenuItem = equipmentMenu;

        Assert.NotNull(viewModel.SelectedSubMenuItem);
        Assert.Same(equipmentMenu.SubMenuItems[0], viewModel.SelectedSubMenuItem);
    }
}
