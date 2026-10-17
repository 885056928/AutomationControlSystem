using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views;

public partial class DiagnosticWindow : Window
{
    private bool _closing, _closed;
    public DiagnosticWindow() : this(new DiagnosticViewModel()) { }
    public DiagnosticWindow(DiagnosticViewModel viewModel)
    {
        InitializeComponent(); DataContext = viewModel;
        Closing += OnClosingRequested;
        viewModel.PropertyChanged += OnViewModelChanged;
    }
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(DiagnosticViewModel.IsConfirmationPending) && sender is DiagnosticViewModel { IsConfirmationPending: true })
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => CancelExecutionButton.Focus()));
    }
    private async void OnExportLogsClick(object sender, RoutedEventArgs args)
    {
        if (DataContext is not DiagnosticViewModel viewModel || viewModel.Logs.Count == 0) return;
        var dialog = new SaveFileDialog { Title = "导出当前窗口日志", Filter = "文本日志 (*.txt)|*.txt", FileName = $"YK_Ethercat_{DateTime.Now:yyyyMMdd_HHmmss}.txt" };
        if (dialog.ShowDialog(this) == true) await viewModel.ExportLogsCommand.ExecuteAsync(dialog.FileName);
    }
    private async void OnClosingRequested(object? sender, CancelEventArgs args)
    {
        if (_closed) return;
        args.Cancel = true;
        if (_closing || DataContext is not DiagnosticViewModel viewModel) return;
        _closing = true;
        try { await viewModel.ShutdownAsync(); _closed = true; Close(); }
        catch (Exception error) { viewModel.ReportError(error); _closing = false; }
    }
    protected override void OnClosed(EventArgs args)
    {
        Closing -= OnClosingRequested;
        if (DataContext is DiagnosticViewModel viewModel) viewModel.PropertyChanged -= OnViewModelChanged;
        base.OnClosed(args);
    }
}
