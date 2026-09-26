using System.Windows;
using Language.Services;
using Main.Data;
using Main.Services;
using Main.Views;
using WpfControlLibrary.Services;

namespace Main;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        base.OnStartup(eventArgs);
        LanguageManager.Initialize();
        ThemeManager.Configure(
            new Uri("Resources/IndustrialTheme.xaml", UriKind.Relative),
            new Uri("Resources/IndustrialLightTheme.xaml", UriKind.Relative));

        DatabaseInitializer.Initialize();
        var userService = new UserService(new UserRepository());
        var loginView = new LoginView(userService);
        MainWindow = loginView;
        loginView.Show();
    }
}
