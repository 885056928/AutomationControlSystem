using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views;

public partial class DiagnosticCommandView : UserControl
{
    private DiagnosticViewModel? _observed;
    public DiagnosticCommandView()
    {
        InitializeComponent();
        Loaded += OnLoaded; Unloaded += OnUnloaded; DataContextChanged += OnDataContextChanged;
    }
    private void OnLoaded(object sender, RoutedEventArgs args) { Attach(); FocusCancellation(); }
    private void OnUnloaded(object sender, RoutedEventArgs args) => Detach();
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args) { if (IsLoaded) { Attach(); FocusCancellation(); } }
    private void Attach()
    {
        Detach(); _observed = DataContext as DiagnosticViewModel;
        if (_observed is not null) _observed.PropertyChanged += OnViewModelChanged;
    }
    private void Detach()
    {
        if (_observed is not null) _observed.PropertyChanged -= OnViewModelChanged;
        _observed = null;
    }
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(DiagnosticViewModel.IsConfirmationPending)) FocusCancellation();
    }
    private void FocusCancellation()
    {
        if (DataContext is not DiagnosticViewModel { IsConfirmationPending: true }) return;
        // 页面可能在排队回调执行前卸载或取消，不能让旧页面抢回键盘焦点。
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            if (IsLoaded && DataContext is DiagnosticViewModel { IsConfirmationPending: true }) CancelExecutionButton.Focus();
        }));
    }
    private async void OnExportLogsClick(object sender, RoutedEventArgs args)
    {
        if (DataContext is not DiagnosticViewModel viewModel || viewModel.Logs.Count == 0) return;
        var dialog = new SaveFileDialog { Title = "导出当前窗口日志", Filter = "文本日志 (*.txt)|*.txt", FileName = $"YK_Ethercat_{DateTime.Now:yyyyMMdd_HHmmss}.txt" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await viewModel.ExportLogsCommand.ExecuteAsync(dialog.FileName);
    }
}
