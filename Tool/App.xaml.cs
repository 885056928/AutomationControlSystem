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

        var viewModel = new ToolMainViewModel(
            new BasicConfigService(),
            new RecipeConfigService());

        MainWindow = new ToolMainWindow(viewModel);
        MainWindow.Show();
    }
}