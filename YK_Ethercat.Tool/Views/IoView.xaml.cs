using System.Windows;
using System.Windows.Controls;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views;

/// <summary>视图只转发可见性，硬件操作由模型负责。</summary>
public partial class IoView : UserControl
{
    public IoView()
    {
        InitializeComponent();
        Loaded += OnPageLoaded;
        Unloaded += OnPageUnloaded;
    }

    private void OnPageLoaded(object sender, RoutedEventArgs args)
    {
        if (DataContext is IoViewModel model) model.SetPageActive(true);
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs args)
    {
        if (DataContext is IoViewModel model) model.SetPageActive(false);
    }
}
