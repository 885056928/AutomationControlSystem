using System.Windows.Controls;
using System.Windows;
using System.Windows.Input;
using Pages.ViewModels;
namespace Pages.Views;
public partial class AxisControlView : UserControl
{
    public AxisControlView() => InitializeComponent();

    private const double CompactLayoutWidth = 680;
    private const double SidebarWidth = 220;
    private const double CompactSidebarHeight = 300;
    private const double MinimumWorkspaceHeight = 600;
    private const double MinimumLogHeight = 190;
    private const double MinimumParameterHeight = 230;
    private const double MaximumParameterHeight = 320;
    private const double TabCommandAndPaddingHeight = 74;
    private Window? _ownerWindow;

    private void OnConsoleSizeChanged(object sender, SizeChangedEventArgs e) => UpdateConsoleLayout();

    private void OnMotionTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != AxisMotionTabs) return;
        if (AxisMotionTabs.SelectedIndex != 3 && DataContext is AxisControlViewModel vm) vm.StopJogCommand.Execute(null);
        UpdateConsoleLayout();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AxisControlViewModel vm) vm.IsActive = true;
        _ownerWindow = Window.GetWindow(this);
        if (_ownerWindow is not null) _ownerWindow.Deactivated += OnOwnerDeactivated;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is AxisControlViewModel vm) vm.IsActive = false;
        if (_ownerWindow is not null) _ownerWindow.Deactivated -= OnOwnerDeactivated;
        _ownerWindow = null;
    }

    private void OnOwnerDeactivated(object? sender, EventArgs e) => EndJogInput();

    // 以下仅把按住/松开、键盘与捕获丢失转换为命令，运动时序及停止等待均由 ViewModel 负责。
    private void OnJogMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button button || DataContext is not AxisControlViewModel vm || !vm.StartJogCommand.CanExecute(button.Tag)) return;
        e.Handled = true;
        button.Focus();
        button.CaptureMouse();
        vm.StartJogCommand.Execute(button.Tag);
    }

    private void OnJogMouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        EndJogInput();
        if (sender is Button button && button.IsMouseCaptured) button.ReleaseMouseCapture();
    }
    private void OnJogCaptureLost(object sender, MouseEventArgs e) => EndJogInput();
    private void OnJogKeyboardFocusLost(object sender, KeyboardFocusChangedEventArgs e) => EndJogInput();
    private void OnJogKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Space or Key.Enter)) return;
        e.Handled = true;
        if (!e.IsRepeat && sender is Button button && DataContext is AxisControlViewModel vm && vm.StartJogCommand.CanExecute(button.Tag))
            vm.StartJogCommand.Execute(button.Tag);
    }
    private void OnJogKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Space or Key.Enter)) return;
        e.Handled = true;
        EndJogInput();
    }
    private void EndJogInput()
    {
        if (DataContext is AxisControlViewModel vm) vm.StopJogCommand.Execute(null);
    }

    /// <summary>只调整视图布局：窄容器改为上下排列，保留真实控件和绑定，不重建选择或触发运动。</summary>
    private void UpdateConsoleLayout()
    {
        if (AxisBody is null || AxisViewport is null || AxisStatusPanel is null || AxisOperationsPanel is null) return;
        var compact = AxisViewport.ActualWidth < CompactLayoutWidth;
        if (AxisMotionTabs is not null)
        {
            var header = AxisMotionTabs.Template?.FindName("MotionTabsHeader", AxisMotionTabs) as Border;
            var headerHeight = (header?.ActualHeight ?? 40) + (header?.Margin.Bottom ?? 10);
            var parameterHeight = Math.Clamp(AxisViewport.ActualHeight - AxisStatusPanel.ActualHeight - AxisStatusPanel.Margin.Bottom
                - MinimumLogHeight - AxisOperationsPanel.Margin.Bottom - headerHeight - TabCommandAndPaddingHeight,
                MinimumParameterHeight, MaximumParameterHeight);
            foreach (TabItem item in AxisMotionTabs.Items)
                if (item.Content is Grid panel)
                    foreach (var scroller in panel.Children.OfType<ScrollViewer>()) scroller.MaxHeight = parameterHeight;
        }
        // 状态和操作区会随文字换行及运动选项卡内容而增高，按真实尺寸保留日志空间，避免固定高度裁掉底部。
        var measuredHeight = AxisStatusPanel.ActualHeight + AxisStatusPanel.Margin.Bottom
            + AxisOperationsPanel.ActualHeight + AxisOperationsPanel.Margin.Bottom + MinimumLogHeight;
        var workspaceHeight = Math.Max(MinimumWorkspaceHeight, measuredHeight);
        AxisBody.ColumnDefinitions[0].Width = compact ? new GridLength(1, GridUnitType.Star) : new GridLength(SidebarWidth);
        AxisBody.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 14);
        AxisBody.ColumnDefinitions[2].Width = compact ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        AxisBody.RowDefinitions[0].Height = compact ? new GridLength(CompactSidebarHeight) : new GridLength(1, GridUnitType.Star);
        AxisBody.RowDefinitions[1].Height = compact ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumnSpan(AxisSidebar, compact ? 3 : 1);
        Grid.SetColumn(AxisWorkspace, compact ? 0 : 2);
        Grid.SetRow(AxisWorkspace, compact ? 1 : 0);
        Grid.SetColumnSpan(AxisWorkspace, compact ? 3 : 1);
        AxisWorkspace.Margin = new Thickness(0, compact ? 14 : 0, 0, 0);
        AxisBody.Height = Math.Max(AxisViewport.ActualHeight, workspaceHeight + (compact ? CompactSidebarHeight + 14 : 0));
    }

    // 仅处理视图滚动；日志记录、清除与导出均由 ViewModel 负责。
    private void AxisLogDisplay_OnTextChanged(object sender, TextChangedEventArgs e)
        => ((TextBox)sender).ScrollToEnd();
}
