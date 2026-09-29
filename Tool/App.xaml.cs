using System.Windows;
using BasicConfig.Services;
using RecipeConfig.Services;
using Tool.ViewModels;
using Tool.Views;

namespace Tool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        base.OnStartup(eventArgs);

        var appConfig = new Common.Services.AppConfigService();
        var viewModel = new ToolMainViewModel(
            new BasicConfigService(appConfig: appConfig),
            new RecipeConfigService(appConfig: appConfig));

        MainWindow = new ToolMainWindow(viewModel);
        MainWindow.Show();
    }
}