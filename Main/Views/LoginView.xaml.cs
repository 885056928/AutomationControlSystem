using System.IO;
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
        MainViewModel mainViewModel;
        try
        {
            // 菜单配置先加载成功才创建主窗口，避免配置错误留下窗口订阅或终止程序。
            mainViewModel = new MainViewModel(eventArgs.Username, _userService, _recipeConfigService, _logService, _appConfigService);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logService.Alarm("加载主界面菜单配置失败", "Login", exception: exception);
            _userService.SignOut();
            _logService.SetCurrentUser("SYSTEM");
            _viewModel.Password = string.Empty;
            _viewModel.ShowConfigurationError(exception.Message);
            return;
        }
        var mainWindow = new MainWindow(_userService, _recipeConfigService, _basicConfigService, _logService, _appConfigService)
        {
            DataContext = mainViewModel
        };

        Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
        Close();
    }
}
