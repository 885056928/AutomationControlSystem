using System.Windows;
using BasicConfig.Services;
using BasicConfig.ViewModels;

namespace BasicConfig.Views;

public partial class DeviceParametersWindow : Window
{
    public DeviceParametersWindow()
        : this(new BasicConfigService())
    {
    }

    public DeviceParametersWindow(BasicConfigService configService)
    {
        InitializeComponent();
        DataContext = new DeviceParametersViewModel(configService);
    }
}