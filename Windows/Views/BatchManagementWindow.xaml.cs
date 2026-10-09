using System.Windows;
using BasicConfig.Services;
using Common.Services;
using Windows.ViewModels;

namespace Windows.Views;

public partial class BatchManagementWindow : Window
{
    public bool IsSaved { get; private set; }

    public BatchManagementWindow(BasicConfigService configuration, IUserService users)
    {
        InitializeComponent();
        var viewModel = new BatchManagementViewModel(configuration, users);
        viewModel.CloseRequested += OnCloseRequested;
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        Loaded -= OnLoaded;
        NewBatchNumberEditor.Focus();
    }

    private void OnHeaderMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs args)
    {
        // 无系统标题栏的圆角窗口通过自定义标题区域拖动。
        if (args.ChangedButton == System.Windows.Input.MouseButton.Left) DragMove();
    }

    private void OnCloseRequested(bool saved) { IsSaved = saved; Close(); }

    protected override void OnClosed(EventArgs args)
    {
        if (DataContext is BatchManagementViewModel viewModel)
        {
            viewModel.CloseRequested -= OnCloseRequested;
            viewModel.Dispose();
        }
        base.OnClosed(args);
    }
}
