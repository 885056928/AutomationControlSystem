using System.Windows;
using Main.ViewModels;

namespace Main.Views;

public partial class LoginView : Window
{
    private readonly LoginViewModel _viewModel;

    public LoginView()
    {
        InitializeComponent();

        _viewModel = (LoginViewModel)DataContext;
        _viewModel.LoginSucceeded += OnLoginSucceeded;
    }

    protected override void OnClosed(EventArgs eventArgs)
    {
        _viewModel.LoginSucceeded -= OnLoginSucceeded;
        base.OnClosed(eventArgs);
    }

    private void OnLoginSucceeded(object? sender, LoginSucceededEventArgs eventArgs)
    {
        var mainWindow = new MainWindow
        {
            DataContext = new MainViewModel(eventArgs.Username)
        };

        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }
}
