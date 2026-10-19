using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views;

/// <summary>视图只转发可见性、编辑焦点和确认焦点，硬件操作由模型负责。</summary>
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

    private void OnAddressFocusChanged(object sender, KeyboardFocusChangedEventArgs args)
    {
        if (DataContext is IoViewModel model) model.SetAddressEditing(args.NewFocus is TextBox);
    }

    /// <summary>确认面板布局完成后聚焦取消，防止连续按键误写输出。</summary>
    private void OnConfirmationVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is true)
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(FocusCancellation));
    }

    private void FocusCancellation()
    {
        if (IsLoaded && IoConfirmationPanel.IsVisible) IoCancelButton.Focus();
    }
}
