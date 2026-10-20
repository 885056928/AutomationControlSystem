using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace YK_Ethercat.Tool.Views;

public partial class SystemView : UserControl
{
    public SystemView() => InitializeComponent();

    private UIElement? _focusBeforeConfirmation;

    /// <summary>确认弹窗显示后将焦点放到取消，防止连续按键误确认复位。</summary>
    private void OnConfirmationVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (args.NewValue is true)
        {
            _focusBeforeConfirmation = Keyboard.FocusedElement as UIElement;
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(FocusResetCancellation));
        }
        else
        {
            if (IsLoaded && _focusBeforeConfirmation is { IsEnabled: true, IsVisible: true } previous) previous.Focus();
            _focusBeforeConfirmation = null;
        }
    }

    /// <summary>延后到布局完成再聚焦；页面卸载或请求取消后不抢夺其他页面焦点。</summary>
    private void FocusResetCancellation()
    {
        if (IsLoaded && ResetConfirmationPanel.IsVisible) ResetCancelButton.Focus();
    }
}
