using System.Windows;
using BasicConfig.Services;
using BasicConfig.ViewModels;
using Common.Services;

namespace BasicConfig.Views;

public partial class DeviceParametersWindow : Window
{
    public DeviceParametersWindow()
        : this(new BasicConfigService(appConfig: new AppConfigService()))
    {
    }

    public DeviceParametersWindow(BasicConfigService configService, IUserService? users = null)
    {
        InitializeComponent();
        var viewModel = new DeviceParametersViewModel(configService, users);
        viewModel.CloseRequested += OnCloseRequested;
        DataContext = viewModel;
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
