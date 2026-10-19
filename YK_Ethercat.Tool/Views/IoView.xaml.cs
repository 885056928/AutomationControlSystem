using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using YK_Ethercat.Tool.ViewModels;

namespace YK_Ethercat.Tool.Views;

/// <summary>视图只转发可见性及编辑焦点，硬件操作由模型负责。</summary>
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

    /// <summary>点击状态区或空白处结束地址编辑并恢复轮询，输入框及按钮保留原有焦点行为。</summary>
    private void OnPageMouseDown(object sender, MouseButtonEventArgs args)
    {
        var source = args.OriginalSource as DependencyObject;
        while (source is not null && source != this)
        {
            if (source is TextBoxBase or ButtonBase) return;
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }
        Focus();
    }

}
