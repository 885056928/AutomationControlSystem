using System.Windows;
using YK_Ethercat.Tool.ViewModels;
using YK_Ethercat.Tool.Views;

namespace YK_Ethercat.Tool;

public partial class App : Application
{
    /// <summary>先显示窗口，再由共享任务入口连接本机 Runtime，连接失败仍可在系统页手动重试。</summary>
    private async void OnApplicationStartup(object sender, StartupEventArgs args)
    {
        var viewModel = new MainWindowViewModel();
        MainWindow = new MainWindow(viewModel);
        MainWindow.Show();
        try
        {
            await viewModel.InitializeAsync();
        }
        catch (Exception error)
        {
            viewModel.ReportError(error);
        }
    }
}
