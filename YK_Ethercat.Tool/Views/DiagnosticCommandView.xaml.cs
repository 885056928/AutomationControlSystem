using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views;

public partial class DiagnosticCommandView : UserControl
{
    public DiagnosticCommandView()
    {
        InitializeComponent();
        Loaded += OnLoaded; Unloaded += OnUnloaded; DataContextChanged += OnDataContextChanged;
    }

    private MainWindowViewModel? _observed;
    private void OnLoaded(object sender, RoutedEventArgs args) { Attach(); FocusCancellation(); }
    private void OnUnloaded(object sender, RoutedEventArgs args) => Detach();
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args) { if (IsLoaded) { Attach(); FocusCancellation(); } }
    private void Attach()
    {
        Detach(); _observed = DataContext as MainWindowViewModel;
        if (_observed is not null) _observed.PropertyChanged += OnViewModelChanged;
    }
    private void Detach()
    {
        if (_observed is not null) _observed.PropertyChanged -= OnViewModelChanged;
        _observed = null;
    }
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MainWindowViewModel.IsConfirmationPending)) FocusCancellation();
    }
    private void FocusCancellation()
    {
        if (DataContext is not MainWindowViewModel { IsConfirmationPending: true }) return;
        // 页面可能在排队回调执行前卸载或取消，不能让旧页面抢回键盘焦点。
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            if (IsLoaded && DataContext is MainWindowViewModel { IsConfirmationPending: true }) CancelExecutionButton.Focus();
        }));
    }
    private void OnEditorLayoutSizeChanged(object sender, SizeChangedEventArgs args)
    {
        // 统一日志栏占用右侧空间后，窄页面将请求与返回上下排列，避免 JSON 编辑区过窄。
        var stacked = args.NewSize.Width < 560;
        EditorLayout.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        EditorLayout.ColumnDefinitions[1].Width = new GridLength(stacked ? 0 : 12);
        EditorLayout.ColumnDefinitions[2].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        EditorLayout.RowDefinitions[1].Height = new GridLength(stacked ? 10 : 0);
        EditorLayout.RowDefinitions[2].Height = stacked ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetRow(ResultPanel, stacked ? 2 : 0); Grid.SetColumn(ResultPanel, stacked ? 0 : 2);
    }
}
