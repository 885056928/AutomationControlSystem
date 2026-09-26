using System.Windows;
using Language.Services;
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

        var loginView = new LoginView();
        MainWindow = loginView;
        loginView.Show();
    }
}
