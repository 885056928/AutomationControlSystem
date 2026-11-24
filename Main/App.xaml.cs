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
            MessageDialogService.ShowError("程序已打开,请勿重复启动", "启动失败");
            Shutdown(1);
            return;
        }

        base.OnStartup(eventArgs);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        _appConfigService = new AppConfigService();
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        _appConfigService.SetVersion(version);

        _logService = CreateLogService(_appConfigService);
        _logService.SetCurrentUser("SYSTEM");
        _logService.Operation("软件启动", "Main");

        LanguageManager.Initialize(_appConfigService.Current.Language);
        LanguageManager.LanguageChanged += OnLanguageChanged;

        ThemeManager.Configure(
            new Uri("pack://application:,,,/WpfControlLibrary;component/Themes/IndustrialTheme.xaml", UriKind.Absolute),
            new Uri("pack://application:,,,/WpfControlLibrary;component/Themes/IndustrialLightTheme.xaml", UriKind.Absolute));
        ThemeManager.SetTheme(string.Equals(_appConfigService.Current.Theme, "Light", StringComparison.OrdinalIgnoreCase));
        ThemeManager.ThemeChanged += OnThemeChanged;

        DatabaseInitializer.Initialize();
        var userService = new UserService(new UserRepository());
        var basicConfigService = new BasicConfigService(appConfig: _appConfigService);
        var recipeConfigService = new RecipeConfigService(appConfig: _appConfigService);
        basicConfigService.Load();
        // IO 文件沿用缺失时创建的配置机制，保留现场已保存的点位与接线信息。
        var ioConfigService = new IoConfigService();
        ioConfigService.LoadInputs();
        ioConfigService.LoadOutputs();
        new SolenoidValveConfigService().EnsureCreated();
        new TeachPointConfigService().EnsureCreated();
        // 轴配置仅在缺失时创建示例，已有现场参数不随启动被覆盖。
        var axes = new AxisConfigService().Load();
        // 每轴速度仅补齐缺失文件，已有现场速度不随启动被覆盖。
        new AxisSpeedConfigService().EnsureCreated(axes);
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

    private static ILogService CreateLogService(AppConfigService configService)
    {
        try
        {
            return new SerilogLogService(new LogStorageOptions(
                configService.Current.LogDirectory,
                configService.Current.LogRetentionDays,
                configService.Current.LogMaxSizeMb));
        }
        catch (Exception exception)
        {
            try
            {
                var fallback = new SerilogLogService(LogStorageOptions.CreateDefault(AppContext.BaseDirectory));
                fallback.Alarm(
                    "配置日志目录不可用，已回退到默认日志目录",
                    "Main",
                    new { configService.Current.LogDirectory },
                    exception);
                return fallback;
            }
            catch
            {
                return new NullLogService();
            }
        }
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
