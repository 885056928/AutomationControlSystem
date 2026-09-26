using System.Windows;
using Language.Services;
using Main.Views;

namespace Main;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        base.OnStartup(eventArgs);
        LanguageManager.Initialize();

        var loginView = new LoginView();
        MainWindow = loginView;
        loginView.Show();
    }
}
