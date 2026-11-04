using System.Windows.Controls;
namespace Pages.Views;
public partial class IoControlView : UserControl
{
    public IoControlView() => InitializeComponent();

    private void OnLogTextChanged(object sender, TextChangedEventArgs e)
    {
        ((TextBox)sender).ScrollToEnd();
    }
}
