using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace YK_Ethercat.Tool.Views;

public partial class AxisView : UserControl
{
    public AxisView() => InitializeComponent();

    /// <summary>确认区布局完成后聚焦取消，让键盘操作与系统页保持一致。</summary>
    private void OnConfirmationVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is not true) return;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(FocusAxisCancellation));
    }

    /// <summary>切页或取消请求后不再抢焦点；聚焦同时让滚动容器显示确认按钮。</summary>
    private void FocusAxisCancellation()
    {
        if (IsLoaded && AxisConfirmationPanel.IsVisible) AxisCancelButton.Focus();
    }
}
