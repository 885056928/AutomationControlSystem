using System.Windows;
using Common.Services;
using Common.Logging;
using Main.ViewModels;
using RecipeConfig.Services;

namespace Main.Views;

public partial class LoginView : Window
{
    private readonly LoginViewModel _viewModel;
    private readonly IUserService _userService;
    private readonly RecipeConfigService _recipeConfigService;
    private readonly ILogService _logService;

    public LoginView(IUserService userService, RecipeConfigService recipeConfigService, ILogService logService)
    {
        InitializeComponent();

        _userService = userService;
        _recipeConfigService = recipeConfigService;
        _logService = logService;
        _viewModel = new LoginViewModel(userService, _logService);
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
        var mainWindow = new MainWindow(_userService, _recipeConfigService, _logService)
        {
            DataContext = new MainViewModel(eventArgs.Username, _userService, _recipeConfigService, _logService)
        };

        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }
}
