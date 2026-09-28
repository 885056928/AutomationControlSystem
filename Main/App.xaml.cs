using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Language.Services;
using Common.Data;
using Common.Services;
using Common.Logging;
using BasicConfig.Services;
using Main.Views;
using RecipeConfig.Services;
using WpfControlLibrary.Services;
using Main.Startup;

namespace Main;

public partial class App : Application
{
    private AppConfigService? _appConfigService;
    private ILogService? _logService;
    private SingleInstanceGuard? _singleInstanceGuard;

    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        _singleInstanceGuard = SingleInstanceGuard.TryAcquire();
        if (_singleInstanceGuard is null)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            new StartupErrorWindow().ShowDialog();
            Shutdown(1);
            return;
        }

        base.OnStartup(eventArgs);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        _logService = new SerilogLogService();
        _logService.SetCurrentUser("SYSTEM");
        _logService.Operation("软件启动", "Main");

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
        var basicConfigService = new BasicConfigService();
        var recipeConfigService = new RecipeConfigService();
        basicConfigService.Load();
        recipeConfigService.Load();
        var loginView = new LoginView(userService, recipeConfigService, basicConfigService, _logService, _appConfigService!);
        MainWindow = loginView;
        loginView.Show();
    }

    protected override void OnExit(ExitEventArgs eventArgs)
    {
        try
        {
            DispatcherUnhandledException -= OnDispatcherUnhandledException;
            LanguageManager.LanguageChanged -= OnLanguageChanged;
            ThemeManager.ThemeChanged -= OnThemeChanged;
            _logService?.Operation("软件退出", "Main");
            _logService?.Dispose();
        }
        finally
        {
            _singleInstanceGuard?.Dispose();
            _singleInstanceGuard = null;
        }
        base.OnExit(eventArgs);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs eventArgs)
    {
        _logService?.Alarm(
            "界面发生未处理异常",
            "Application",
            new { ExceptionType = eventArgs.Exception.GetType().FullName, eventArgs.Exception.Message },
            eventArgs.Exception);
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
