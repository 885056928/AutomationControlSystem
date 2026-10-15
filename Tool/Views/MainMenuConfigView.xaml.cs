using System.Windows;
using System.Windows.Controls;
using Tool.ViewModels;

namespace Tool.Views;

public partial class MainMenuConfigView : UserControl
{
    public MainMenuConfigView() => InitializeComponent();
    private void OnSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> args)
    {
        // WPF TreeView 的 SelectedItem 为只读，事件仅桥接选择，编辑与保存仍由 ViewModel 负责。
        if (DataContext is MainMenuConfigViewModel vm) vm.SelectedMenu = args.NewValue as MainMenuEntryViewModel;
    }
}
