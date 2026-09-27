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
}