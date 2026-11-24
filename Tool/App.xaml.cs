using System.IO;
using System.Windows;
using Tool.ViewModels;
using Tool.Views;
using WpfControlLibrary.Services;

namespace Tool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        base.OnStartup(eventArgs);

        try
        {
            var menus = new Common.Services.AppMenuConfigService();
            var config = menus.Load();
            // 功能升级只补齐缺失入口，不能覆盖已有菜单的顺序、标题或隐藏设置。
            var changed = false;
            foreach (var entry in Common.Models.AppMenuDefaults.CreateTool().Menus.Where(menu =>
                menu.Name is "IoConfig" or "AxisConfig" or "SpeedConfig" or "SolenoidValveConfig" or "TeachPointConfig"))
            {
                if (config.Menus.Any(menu => menu.Name == entry.Name)) continue;
                config.Menus.Add(entry);
                changed = true;
            }
            if (changed) menus.Save(config);
            var viewModel = new ToolMainViewModel(menus);

            MainWindow = new ToolMainWindow(viewModel);
            MainWindow.Show();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 配置损坏或不可读时明确报告并停止启动，保留文件供用户修正。
            // 启动失败时提示窗可能是首个 WPF 窗口，关闭提示后由此处统一返回失败退出码。
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            MessageDialogService.ShowError(exception.Message, "配置加载失败");
            Shutdown(1);
        }
    }
}
