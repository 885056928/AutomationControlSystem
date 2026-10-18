using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views;

/// <summary>主窗口常驻日志视图，共用会话日志；文件选择属于纯视图交互。</summary>
public partial class DiagnosticLogView : UserControl
{
    public DiagnosticLogView() => InitializeComponent();

    private async void OnExportLogsClick(object sender, RoutedEventArgs args)
    {
        if (DataContext is not MainWindowViewModel viewModel || !viewModel.CanExportLogs) return;
        try
        {
            var dialog = new SaveFileDialog { Title = "导出当前窗口日志", Filter = "文本日志 (*.txt)|*.txt", FileName = $"YK_Ethercat_{DateTime.Now:yyyyMMdd_HHmmss}.txt" };
            // 路径确定后由现有命令捕获快照，导出任务继续参与窗口关闭等待。
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) await viewModel.ExportLogsCommand.ExecuteAsync(dialog.FileName);
        }
        catch (Exception error) { viewModel.ReportError(error); }
    }
}
