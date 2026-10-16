using System.Windows.Controls;
namespace Pages.Views;
public partial class AxisControlView : UserControl
{
    public AxisControlView() => InitializeComponent();

    // 仅处理视图滚动；日志记录、清除与导出均由 ViewModel 负责。
    private void AxisLogDisplay_OnTextChanged(object sender, TextChangedEventArgs e)
        => ((TextBox)sender).ScrollToEnd();
}
