using System.Windows;

namespace Main.Views;

public partial class StartupErrorWindow : Window
{
    public StartupErrorWindow() => InitializeComponent();

    private void OnConfirmClick(object sender, RoutedEventArgs eventArgs) => Close();
}
