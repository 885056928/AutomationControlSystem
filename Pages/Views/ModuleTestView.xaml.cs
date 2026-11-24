using System.Windows;
using System.Windows.Controls;
using Pages.ViewModels;

namespace Pages.Views;

public partial class ModuleTestView : UserControl
{
    public ModuleTestView() => InitializeComponent();

    // WPF 的 TreeView.SelectedItem 是只读属性，选择由视图事件交给 ViewModel 校验。
    private void OnModuleSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> args)
    {
        if (DataContext is ModuleTestViewModel vm && args.NewValue is ModuleTreeNode node)
        {
            vm.SelectedModule = node.Module;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (DataContext is ModuleTestViewModel vm) vm.IsActive = true;
    }
    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (DataContext is ModuleTestViewModel vm) vm.IsActive = false;
    }
}
