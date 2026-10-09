using System.IO;
using BasicConfig.Services;
using BasicConfig.ViewModels;
using RecipeConfig.Services;
using RecipeConfig.ViewModels;

namespace Tests;

public sealed class ParameterNavigationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"parameter-navigation-{Guid.NewGuid():N}");

    [Fact]
    public void DeviceInformation_RefreshReadsUpdatedIdentityWithoutChangingOtherParameters()
    {
        var service = new BasicConfigService(Path.Combine(_directory, "device.json"));
        using var vm = new DeviceParametersViewModel(service);
        var config = service.Load();
        config.Parameters.Single(parameter => parameter.Key == "DeviceCode").Value = "DEVICE-002";
        service.Save(config);
        vm.RefreshCommand.Execute(null);
        Assert.Equal("DEVICE-002", vm.DeviceCode);
        Assert.Equal("ASSEMBLY-01", vm.StationName);
        Assert.Equal(9, service.Load().Parameters.Count);
    }

    [Fact]
    public void RecipeRefresh_PreservesSelectionAndClearsRemovedContent()
    {
        var service = new RecipeConfigService(Path.Combine(_directory, "recipes.json"));
        using var vm = new RecipeParametersViewModel(service);
        var selectedId = vm.Recipes[1].Id;
        vm.SelectedRecipe = vm.Recipes[1];
        vm.RefreshCommand.Execute(null);
        Assert.Equal(selectedId, vm.SelectedRecipe?.Id);
        service.DeleteRecipe(selectedId);
        vm.RefreshCommand.Execute(null);
        Assert.NotNull(vm.SelectedRecipe);
        Assert.NotEqual(selectedId, vm.SelectedRecipe.Id);
        service.DeleteRecipe(vm.SelectedRecipe.Id);
        vm.RefreshCommand.Execute(null);
        Assert.Null(vm.SelectedRecipe);
        Assert.Empty(vm.Recipes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ParameterWindow_ContainsOnlyInformationPage(bool device)
    {
        await StaTestRunner.RunAsync(() =>
        {
            System.Windows.Window window = device
                ? new BasicConfig.Views.DeviceParametersWindow(new BasicConfigService(Path.Combine(_directory, "device.json")))
                : new RecipeConfig.Views.RecipeParametersWindow(new RecipeConfigService(Path.Combine(_directory, "recipes.json")));
            try
            {
                var content = (System.Windows.FrameworkElement)window.Content;
                content.Measure(new System.Windows.Size(900, 520));
                content.Arrange(new System.Windows.Rect(0, 0, 900, 520));
                content.UpdateLayout();
                var menu = (System.Windows.Controls.ListBox)window.FindName("ParameterMenu");
                var host = (System.Windows.Controls.ContentControl)window.FindName("ParameterContentHost");
                var item = Assert.IsType<System.Windows.Controls.ListBoxItem>(Assert.Single(menu.Items.Cast<object>()));
                Assert.Equal(device ? "DeviceInformation" : "RecipeInformation", item.Tag);
                Assert.Equal(0, menu.SelectedIndex);
                Assert.Same(window.DataContext, host.Content);
            }
            finally { window.Close(); }
        });
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
