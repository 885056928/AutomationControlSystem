using System.Windows;
using Tool.ViewModels;

namespace Tool.Views;

public partial class ToolMainWindow : Window
{
    public ToolMainWindow(ToolMainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnClosed(EventArgs e)
    {
        // 窗口拥有此 ViewModel，关闭时停止时钟并解除订阅，避免窗口被计时器保留。
        if (DataContext is ToolMainViewModel viewModel) viewModel.Dispose();
        base.OnClosed(e);
    }
}