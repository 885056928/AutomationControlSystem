using System.Windows;
using Common.Services;
using Common.Logging;
using BasicConfig.Services;
using Main.ViewModels;
using RecipeConfig.Services;

namespace Main.Views;

public partial class LoginView : Window
{
    private readonly LoginViewModel _viewModel;
    private readonly IUserService _userService;
    private readonly RecipeConfigService _recipeConfigService;
    private readonly BasicConfigService _basicConfigService;
    private readonly ILogService _logService;
    private readonly AppConfigService _appConfigService;

    public LoginView(IUserService userService, RecipeConfigService recipeConfigService, BasicConfigService basicConfigService, ILogService logService, AppConfigService appConfigService)
    {
        InitializeComponent();

        _userService = userService;
        _recipeConfigService = recipeConfigService;
        _basicConfigService = basicConfigService;
        _logService = logService;
        _appConfigService = appConfigService;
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
        if (_userService.CurrentUser?.MustChangePassword == true)
        {
            var changePasswordWindow = new ChangePasswordWindow(_userService, _logService)
            {
                Owner = this
            };

            if (changePasswordWindow.ShowDialog() != true)
            {
                _userService.SignOut();
                _logService.SetCurrentUser("SYSTEM");
                _viewModel.Password = string.Empty;
                return;
            }
        }

        var mainWindow = new MainWindow(_userService, _recipeConfigService, _basicConfigService, _logService, _appConfigService)
        {
            DataContext = new MainViewModel(eventArgs.Username, _userService, _recipeConfigService, _logService, _appConfigService)
        };

        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }
}
