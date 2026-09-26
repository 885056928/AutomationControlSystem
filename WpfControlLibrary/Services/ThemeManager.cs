using System.Windows;

namespace WpfControlLibrary.Services;

public static class ThemeManager
{
    private static Uri? _darkThemeSource;
    private static Uri? _lightThemeSource;

    public static bool IsLightTheme { get; private set; }

    public static event EventHandler? ThemeChanged;

    public static void Configure(Uri darkThemeSource, Uri lightThemeSource)
    {
        _darkThemeSource = darkThemeSource ?? throw new ArgumentNullException(nameof(darkThemeSource));
        _lightThemeSource = lightThemeSource ?? throw new ArgumentNullException(nameof(lightThemeSource));
    }

    public static void SetTheme(bool lightTheme)
    {
        var application = Application.Current;
        if (application is null || _darkThemeSource is null || _lightThemeSource is null)
        {
            IsLightTheme = lightTheme;
            ThemeChanged?.Invoke(null, EventArgs.Empty);
            return;
        }

        var dictionaries = application.Resources.MergedDictionaries;
        var existingDictionary = dictionaries.FirstOrDefault(
            dictionary => dictionary.Source?.OriginalString.Contains("IndustrialTheme.xaml", StringComparison.OrdinalIgnoreCase) == true
                || dictionary.Source?.OriginalString.Contains("IndustrialLightTheme.xaml", StringComparison.OrdinalIgnoreCase) == true);

        var replacement = new ResourceDictionary
        {
            Source = lightTheme ? _lightThemeSource : _darkThemeSource
        };

        if (existingDictionary is null)
        {
            dictionaries.Insert(0, replacement);
        }
        else
        {
            dictionaries[dictionaries.IndexOf(existingDictionary)] = replacement;
        }

        IsLightTheme = lightTheme;
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static void Toggle()
    {
        SetTheme(!IsLightTheme);
    }
}
