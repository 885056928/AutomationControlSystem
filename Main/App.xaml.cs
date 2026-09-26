using System.Windows;
using Main.Views;

namespace Main;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        base.OnStartup(eventArgs);

        var loginView = new LoginView();
        MainWindow = loginView;
        loginView.Show();
    }
}
