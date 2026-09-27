using Windows.ViewModels;

namespace Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void Constructor_WithUsername_UsesUsernameForWelcomeMessage()
    {
        using var viewModel = new MainViewModel("operator", new FakeUserService());

        Assert.Equal("operator", viewModel.Username);
        Assert.Equal("欢迎回来，operator", viewModel.WelcomeMessage);
        Assert.Equal(3, viewModel.MenuItems.Count);
        Assert.Same(viewModel.MenuItems[0], viewModel.SelectedMenuItem);
        Assert.Equal(5, viewModel.MenuItems.Single(item => item.TitleKey == "Menu_Home").SubMenuItems.Count);
        Assert.Equal(6, viewModel.MenuItems.Single(item => item.TitleKey == "Menu_MotionControl").SubMenuItems.Count);
        Assert.Single(viewModel.MenuItems.Single(item => item.TitleKey == "Menu_SystemSettings").SubMenuItems);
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

        var motionMenu = viewModel.MenuItems.Single(item => item.TitleKey == "Menu_MotionControl");
        viewModel.SelectedMenuItem = motionMenu;

        Assert.NotNull(viewModel.SelectedSubMenuItem);
        Assert.Same(motionMenu.SubMenuItems[0], viewModel.SelectedSubMenuItem);
        Assert.Equal("Sub_Motion_AxisControl", viewModel.SelectedSubMenuItem.TitleKey);
    }
}
