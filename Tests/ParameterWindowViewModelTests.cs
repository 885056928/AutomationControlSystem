using System.IO;
using BasicConfig.Services;
using BasicConfig.Views;
using BasicConfig.ViewModels;
using RecipeConfig.Services;
using RecipeConfig.Views;
using RecipeConfig.ViewModels;

namespace Tests;

public sealed class ParameterWindowViewModelTests
{
    [Fact]
    public void DeviceParametersViewModel_LoadsParametersAndConfigPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"device-parameter-window-tests-{Guid.NewGuid():N}");
        var configPath = Path.Combine(directory, "DeviceParameters.json");

        try
        {
            using var viewModel = new DeviceParametersViewModel(new BasicConfigService(configPath));

            Assert.Equal(9, viewModel.Parameters.Count);
            Assert.Equal(configPath, viewModel.ConfigPath);
            Assert.Contains("9", viewModel.StatusMessage);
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
    public void RecipeParametersViewModel_LoadsRecipesAndSelectsFirstRecipe()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"recipe-parameter-window-tests-{Guid.NewGuid():N}");
        var configPath = Path.Combine(directory, "Recipes.json");

        try
        {
            using var viewModel = new RecipeParametersViewModel(new RecipeConfigService(configPath));

            Assert.Equal(2, viewModel.Recipes.Count);
            Assert.NotNull(viewModel.SelectedRecipe);
            Assert.Equal(viewModel.Recipes[0], viewModel.SelectedRecipe);
            Assert.Equal(4, viewModel.SelectedRecipe.Parameters.Count);
            Assert.Equal(configPath, viewModel.ConfigPath);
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
    public async Task ParameterWindows_CanBeConstructed()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"parameter-window-construction-tests-{Guid.NewGuid():N}");
        var deviceConfigPath = Path.Combine(directory, "DeviceParameters.json");
        var recipeConfigPath = Path.Combine(directory, "Recipes.json");

        try
        {
            await StaTestRunner.RunAsync(() =>
            {
                var deviceWindow = new DeviceParametersWindow(new BasicConfigService(deviceConfigPath));
                var recipeWindow = new RecipeParametersWindow(new RecipeConfigService(recipeConfigPath));

                Assert.IsType<DeviceParametersViewModel>(deviceWindow.DataContext);
                Assert.IsType<RecipeParametersViewModel>(recipeWindow.DataContext);

                deviceWindow.Close();
                recipeWindow.Close();
            });
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }}
