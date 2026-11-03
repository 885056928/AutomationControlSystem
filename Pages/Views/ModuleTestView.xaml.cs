using System.Windows;
using System.Windows.Controls;
using Pages.ViewModels;

namespace Pages.Views;

public partial class ModuleTestView : UserControl
{
    public ModuleTestView() => InitializeComponent();
    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (DataContext is ModuleTestViewModel vm) vm.IsActive = true;
    }
    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (DataContext is ModuleTestViewModel vm) vm.IsActive = false;
    }
}
