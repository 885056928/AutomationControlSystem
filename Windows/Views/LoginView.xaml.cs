using System.Windows;
using Common.Services;
using Windows.ViewModels;

namespace Windows.Views;

public partial class LoginView : Window
{
    private readonly LoginViewModel _viewModel;
    private readonly IUserService _userService;

    public LoginView(IUserService userService)
    {
        InitializeComponent();

        _userService = userService;
        _viewModel = new LoginViewModel(userService);
        DataContext = _viewModel;
        _viewModel.LoginSucceeded += OnLoginSucceeded;
    }

    protected override void OnClosed(EventArgs eventArgs)
    {
        _viewModel.LoginSucceeded -= OnLoginSucceeded;
        base.OnClosed(eventArgs);
    }

    private void OnLoginSucceeded(object? sender, LoginSucceededEventArgs eventArgs)
    {
        var mainWindow = new MainWindow(_userService)
        {
            DataContext = new MainViewModel(eventArgs.Username, _userService)
        };

        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }
}
