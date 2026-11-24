using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WpfControlLibrary.Controls;
using WpfControlLibrary.Services;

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

    [Theory]
    [InlineData("IndustrialTheme.xaml", false, 96)]
    [InlineData("IndustrialLightTheme.xaml", true, 144)]
    public async Task ThemeIconRendersAnUnclippedSilhouette(string theme, bool light, int dpi)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var previousTheme = ThemeManager.IsLightTheme;
            try
            {
                var switcher = new ThemeSwitcher();
                switcher.Resources.MergedDictionaries.Add(LoadDictionary(theme));
                var button = Assert.IsType<ToggleButton>(switcher.FindName("ThemeToggle"));
                button.IsChecked = light;
                Layout(switcher, 34, 28);
                var icon = Assert.IsType<Path>(button.Template.FindName(light ? "SunIcon" : "MoonIcon", button));
                Assert.Equal(Visibility.Visible, icon.Visibility);
                Assert.Same(switcher.FindResource("TextPrimaryBrush"), light ? icon.Stroke : icon.Fill);
                AssertIconHasInkAndPadding(switcher, 34, 28, dpi, renderIcon: icon);
            }
            finally
            {
                ThemeManager.SetTheme(previousTheme);
            }
        });
    }

    [Theory]
    [InlineData("IndustrialTheme.xaml", 96)]
    [InlineData("IndustrialLightTheme.xaml", 144)]
    public async Task TraceabilityButtonRendersGearWithoutFontContent(string theme, int dpi)
    {
        await StaTestRunner.RunAsync(() =>
        {
            var icons = (ResourceDictionary)Application.LoadComponent(
                new Uri("/Main;component/Resources/TraceabilityIcons.xaml", UriKind.Relative));
            var presenter = new ContentPresenter { ContentTemplate = (DataTemplate)icons["TraceabilityGearIconTemplate"] };
            presenter.Resources.MergedDictionaries.Add(LoadDictionary(theme));
            Layout(presenter, 28, 36);

            var icon = Assert.IsType<Path>(VisualTreeHelper.GetChild(presenter, 0));
            Assert.False(icon.RenderedGeometry.FillContains(new Point(icon.ActualWidth / 2, icon.ActualHeight / 2)));
            Assert.Same(presenter.FindResource("TextPrimaryBrush"), icon.Fill);
            AssertIconHasInkAndPadding(presenter, 28, 36, dpi, renderIcon: icon);
            presenter.IsEnabled = false;
            Assert.Same(presenter.FindResource("TextSecondaryBrush"), icon.Fill);
        });
    }

    private static void Layout(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    private static void AssertIconHasInkAndPadding(FrameworkElement container, int width, int height, int dpi, Path renderIcon)
    {
        var visual = new DrawingVisual();
        var offset = renderIcon.TranslatePoint(new Point(), container);
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(renderIcon), null,
                new Rect(offset.X, offset.Y, renderIcon.ActualWidth, renderIcon.ActualHeight));
        }

        var scale = dpi / 96d;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        var painted = 0;
        for (var y = 0; y < bitmap.PixelHeight; y++)
        {
            for (var x = 0; x < bitmap.PixelWidth; x++)
            {
                if (pixels[y * stride + x * 4 + 3] < 96) continue;
                Assert.InRange(x, 1, bitmap.PixelWidth - 2);
                Assert.InRange(y, 1, bitmap.PixelHeight - 2);
                painted++;
            }
        }
        Assert.True(painted >= 65 * scale * scale, $"图标绘制像素不足：{painted}");
    }

    private static ResourceDictionary LoadDictionary(string fileName)
    {
        return (ResourceDictionary)Application.LoadComponent(
            new Uri($"/WpfControlLibrary;component/Themes/{fileName}", UriKind.Relative));
    }
}
