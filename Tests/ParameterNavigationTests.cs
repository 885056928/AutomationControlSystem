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
    [InlineData(true, "IndustrialTheme.xaml")]
    [InlineData(false, "IndustrialLightTheme.xaml")]
    public async Task ParameterWindow_RendersRoundedShadowAndInformationPage(bool device, string theme)
    {
        await StaTestRunner.RunAsync(() =>
        {
            System.Windows.Window window = device
                ? new BasicConfig.Views.DeviceParametersWindow(new BasicConfigService(Path.Combine(_directory, "device.json")))
                : new RecipeConfig.Views.RecipeParametersWindow(new RecipeConfigService(Path.Combine(_directory, "recipes.json")));
            try
            {
                window.Resources.MergedDictionaries.Insert(0, new System.Windows.ResourceDictionary
                {
                    Source = new Uri("/WpfControlLibrary;component/Themes/" + theme, UriKind.Relative)
                });
                window.ShowInTaskbar = false;
                window.Opacity = 0;
                window.Show();
                window.UpdateLayout();

                Assert.True(window.AllowsTransparency);
                Assert.Equal(System.Windows.WindowStyle.None, window.WindowStyle);
                var frame = Assert.IsType<System.Windows.Controls.Border>(window.Template.FindName("WindowFrame", window));
                Assert.Equal(new System.Windows.CornerRadius(12), frame.CornerRadius);
                var frameOrigin = frame.TranslatePoint(new System.Windows.Point(), window);
                var root = (System.Windows.FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)window.ActualWidth, (int)window.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(root);

                // 透明边缘应逐渐过渡到阴影，再过渡到不透明的窗体。
                var centerX = (int)(frameOrigin.X + frame.ActualWidth / 2);
                var frameBottom = (int)(frameOrigin.Y + frame.ActualHeight);
                Assert.Equal(0, AlphaAt(centerX, bitmap.PixelHeight - 1));
                Assert.InRange(AlphaAt(centerX, frameBottom + 7), 1, 254);
                Assert.Equal(255, AlphaAt(centerX, frameBottom - 3));
                Assert.InRange(AlphaAt((int)frameOrigin.X + 1, (int)frameOrigin.Y + 1), 0, 254);

                int AlphaAt(int x, int y)
                {
                    var pixel = new byte[4];
                    bitmap.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
                    return pixel[3];
                }

                var menu = (System.Windows.Controls.ListBox)window.FindName("ParameterMenu");
                var host = (System.Windows.Controls.ContentControl)window.FindName("ParameterContentHost");
                var item = Assert.IsType<System.Windows.Controls.ListBoxItem>(Assert.Single(menu.Items.Cast<object>()));
                Assert.Equal(device ? "DeviceInformation" : "RecipeInformation", item.Tag);
                Assert.Equal(0, menu.SelectedIndex);
                Assert.Same(window.DataContext, host.Content);
            }
            finally
            {
                window.Close();
            }
        });
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
    }
}
