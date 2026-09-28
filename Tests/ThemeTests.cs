using System.Collections;
using System.Windows;
using System.Windows.Media;

namespace Tests;

public sealed class ThemeTests
{
    [Fact]
    public async Task ThemeDictionaries_ContainParallelKeys()
    {
        await StaTestRunner.RunAsync(() =>
        {
            var dark = LoadDictionary("IndustrialTheme.xaml");
            var light = LoadDictionary("IndustrialLightTheme.xaml");

            Assert.Equal(dark.Count, light.Count);

            foreach (DictionaryEntry entry in dark)
            {
                Assert.True(light.Contains(entry.Key), $"Missing light theme resource: {entry.Key}");
            }

            var darkCanvas = (SolidColorBrush)dark["CanvasBrush"];
            var lightCanvas = (SolidColorBrush)light["CanvasBrush"];
            Assert.NotEqual(darkCanvas.Color, lightCanvas.Color);
        });
    }

    private static ResourceDictionary LoadDictionary(string fileName)
    {
        return (ResourceDictionary)Application.LoadComponent(
            new Uri($"/WpfControlLibrary;component/Themes/{fileName}", UriKind.Relative));
    }
}
