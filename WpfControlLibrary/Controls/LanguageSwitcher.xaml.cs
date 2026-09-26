using System.Windows;
using System.Windows.Controls;
using Language.Services;

namespace WpfControlLibrary.Controls;

public partial class LanguageSwitcher : UserControl
{
    private bool _isUpdatingSelection;

    public LanguageSwitcher()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        LanguageManager.LanguageChanged += OnLanguageChanged;
        UpdateSelection();
    }

    private void OnUnloaded(object sender, RoutedEventArgs eventArgs)
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    private void OnChineseChecked(object sender, RoutedEventArgs eventArgs)
    {
        if (_isUpdatingSelection)
        {
            return;
        }

        LanguageManager.SetLanguage(LanguageManager.Chinese);
    }

    private void OnEnglishChecked(object sender, RoutedEventArgs eventArgs)
    {
        if (_isUpdatingSelection)
        {
            return;
        }

        LanguageManager.SetLanguage(LanguageManager.English);
    }

    private void OnLanguageChanged(object? sender, EventArgs eventArgs)
    {
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        _isUpdatingSelection = true;

        try
        {
            ChineseButton.IsChecked = LanguageManager.CurrentLanguage == LanguageManager.Chinese;
            EnglishButton.IsChecked = LanguageManager.CurrentLanguage == LanguageManager.English;
        }
        finally
        {
            _isUpdatingSelection = false;
        }
    }
}
