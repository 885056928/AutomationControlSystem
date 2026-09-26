using System.Windows;
using System.Windows.Controls;
using WpfControlLibrary.Services;

namespace WpfControlLibrary.Controls;

public partial class ThemeSwitcher : UserControl
{
    private bool _isUpdatingSelection;

    public ThemeSwitcher()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        ThemeManager.ThemeChanged += OnThemeChanged;
        UpdateSelection();
    }

    private void OnUnloaded(object sender, RoutedEventArgs eventArgs)
    {
        ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeToggleChecked(object sender, RoutedEventArgs eventArgs)
    {
        if (!_isUpdatingSelection)
        {
            ThemeManager.SetTheme(true);
        }
    }

    private void OnThemeToggleUnchecked(object sender, RoutedEventArgs eventArgs)
    {
        if (!_isUpdatingSelection)
        {
            ThemeManager.SetTheme(false);
        }
    }

    private void OnThemeChanged(object? sender, EventArgs eventArgs)
    {
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        _isUpdatingSelection = true;

        try
        {
            ThemeToggle.IsChecked = ThemeManager.IsLightTheme;
        }
        finally
        {
            _isUpdatingSelection = false;
        }
    }
}
