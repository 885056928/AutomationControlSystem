using System.Windows;
using BasicConfig.Services;
using BasicConfig.ViewModels;
using Common.Services;

namespace BasicConfig.Views;

public partial class DeviceParametersWindow : Window
{
    private readonly string? _initialParameterKey;

    public DeviceParametersWindow()
        : this(new BasicConfigService(appConfig: new AppConfigService()))
    {
    }

    public DeviceParametersWindow(BasicConfigService configService, IUserService? users = null, string? initialParameterKey = null)
    {
        _initialParameterKey = initialParameterKey;
        InitializeComponent();
        Loaded += OnLoaded;
        var viewModel = new DeviceParametersViewModel(configService, users);
        viewModel.CloseRequested += OnCloseRequested;
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        Loaded -= OnLoaded;
        // 齿轮入口只定位编辑框，不改变窗口草稿或保存行为。
        if (_initialParameterKey is null) return;
        if (ParameterContentHost.ContentTemplate.FindName(_initialParameterKey + "Editor", ParameterContentHost) is System.Windows.Controls.TextBox editor)
        {
            editor.Focus();
            editor.SelectAll();
            editor.BringIntoView();
        }
    }

    public bool IsSaved { get; private set; }

    private void OnCloseRequested(bool saved)
    {
        IsSaved = saved;
        Close();
    }

    private void OnHeaderMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 1 && e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is DeviceParametersViewModel viewModel)
        {
            viewModel.CloseRequested -= OnCloseRequested;
            viewModel.Dispose();
        }
        base.OnClosed(e);
    }
}
