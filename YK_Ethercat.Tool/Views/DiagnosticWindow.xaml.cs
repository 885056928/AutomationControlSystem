using System.ComponentModel;
using System.Windows;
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
        base.OnClosed(args);
    }
}
