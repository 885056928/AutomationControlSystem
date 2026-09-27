using System.IO;
using Main.ViewModels;
using RecipeConfig.Services;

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
        Assert.Equal(2, viewModel.MenuItems.Single(item => item.TitleKey == "Menu_SystemSettings").SubMenuItems.Count);
        Assert.Contains(viewModel.MenuItems.Single(item => item.TitleKey == "Menu_SystemSettings").SubMenuItems, item => item.PageKey == "LogManagement");
    }

    [Fact]
    public void Constructor_WithRecipeConfig_LoadsActiveRecipeAndTraceabilityDefaults()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"main-view-model-recipe-tests-{Guid.NewGuid():N}");
        var configPath = Path.Combine(directory, "Recipes.json");

        try
        {
            var recipeService = new RecipeConfigService(configPath);
            var recipeConfiguration = recipeService.Load();
            recipeConfiguration.Recipes[0].Name = "当前测试配方";
            recipeConfiguration.ActiveRecipeId = recipeConfiguration.Recipes[0].Id;
            recipeService.Save(recipeConfiguration);

            using var viewModel = new MainViewModel("operator", new FakeUserService(), recipeService);

            Assert.Equal("当前测试配方", viewModel.CurrentRecipeName);
            Assert.Equal("--", viewModel.BatchNumber);
            Assert.Equal("--", viewModel.WaferNumber);
            Assert.Equal("--", viewModel.TapeNumber);

            viewModel.SetTraceabilityNumbers("BATCH-001", "WAFER-002", "TAPE-003");

            Assert.Equal("BATCH-001", viewModel.BatchNumber);
            Assert.Equal("WAFER-002", viewModel.WaferNumber);
            Assert.Equal("TAPE-003", viewModel.TapeNumber);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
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
