using System.Windows.Controls;
using System.Windows;
namespace Pages.Views;
public partial class AxisControlView : UserControl
{
    public AxisControlView() => InitializeComponent();

    private const double CompactLayoutWidth = 680;
    private const double SidebarWidth = 220;
    private const double CompactSidebarHeight = 300;
    private const double MinimumWorkspaceHeight = 700;
    private const double MinimumLogHeight = 190;

    private void OnConsoleSizeChanged(object sender, SizeChangedEventArgs e) => UpdateConsoleLayout();

    private void OnSpeedReferenceChanged(object sender, RoutedEventArgs e) => UpdateConsoleLayout();

    /// <summary>只调整视图布局：窄容器改为上下排列，保留真实控件和绑定，不重建选择或触发运动。</summary>
    private void UpdateConsoleLayout()
    {
        if (AxisBody is null || AxisViewport is null || AxisStatusPanel is null || AxisOperationsPanel is null) return;
        var compact = AxisViewport.ActualWidth < CompactLayoutWidth;
        // 状态和操作区会随文字换行及参考参数展开而增高，按真实尺寸保留日志空间，避免固定高度裁掉底部。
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
