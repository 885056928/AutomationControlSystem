using System.Reflection;
using System.Windows;
using Language.Services;
using Common.Data;
using Common.Services;
using Main.Views;
using RecipeConfig.Services;
using WpfControlLibrary.Services;

namespace Main;

public partial class App : Application
{
    private AppConfigService? _appConfigService;

    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        base.OnStartup(eventArgs);

        _appConfigService = new AppConfigService();
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        _appConfigService.SetVersion(version);

        LanguageManager.Initialize(_appConfigService.Current.Language);
        LanguageManager.LanguageChanged += OnLanguageChanged;

        ThemeManager.Configure(
            new Uri("Resources/IndustrialTheme.xaml", UriKind.Relative),
            new Uri("Resources/IndustrialLightTheme.xaml", UriKind.Relative));
        ThemeManager.SetTheme(string.Equals(_appConfigService.Current.Theme, "Light", StringComparison.OrdinalIgnoreCase));
        ThemeManager.ThemeChanged += OnThemeChanged;

        DatabaseInitializer.Initialize();
        var userService = new UserService(new UserRepository());
        var recipeConfigService = new RecipeConfigService();
        var loginView = new LoginView(userService, recipeConfigService);
        MainWindow = loginView;
        loginView.Show();
    }

    protected override void OnExit(ExitEventArgs eventArgs)
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        base.OnExit(eventArgs);
    }

    private void OnLanguageChanged(object? sender, EventArgs eventArgs)
    {
        _appConfigService?.SetLanguage(LanguageManager.CurrentLanguage);
    }

    private void OnThemeChanged(object? sender, EventArgs eventArgs)
    {
        _appConfigService?.SetTheme(ThemeManager.IsLightTheme);
    }
}
