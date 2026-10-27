using System.Windows;
using Common.Services;
using Common.Logging;
using BasicConfig.Services;
using Main.ViewModels;
using RecipeConfig.Services;
using WpfControlLibrary.Services;
using Language.Services;

namespace Main.Views;

public partial class LoginView : Window
{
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
        Closing += OnClosingRequested;
    }

    private MainViewModel? _pendingMainViewModel;
    private Task? _openingTask;
    private bool _isClosing;
    private bool _closeInProgress;
    private bool _allowClose;
    private readonly LoginViewModel _viewModel;
    private readonly IUserService _userService;
    private readonly RecipeConfigService _recipeConfigService;
    private readonly BasicConfigService _basicConfigService;
    private readonly ILogService _logService;
    private readonly AppConfigService _appConfigService;


    protected override void OnClosed(EventArgs eventArgs)
    {
        _viewModel.LoginSucceeded -= OnLoginSucceeded;
        Closing -= OnClosingRequested;
        base.OnClosed(eventArgs);
    }

    private async void OnLoginSucceeded(object? sender, LoginSucceededEventArgs eventArgs)
    {
        if (_viewModel.IsInitializing || _isClosing) return;
        _viewModel.IsInitializing = true;
        _openingTask = OpenMainWindowAsync(eventArgs.Username);
        await _openingTask;
    }

    /// <summary>先准备运行资源，成功后才创建和显示主窗口，避免先出现不可操作的主界面。</summary>
    private async Task OpenMainWindowAsync(string username)
    {
        MainWindow? mainWindow = null;
        try
        {
            _pendingMainViewModel = new MainViewModel(username, _userService, _recipeConfigService, _logService, _appConfigService);
            await _pendingMainViewModel.InitializeMotionAsync();
            if (_isClosing) return;
            // 运行就绪与角色权限分开：无开始/复位权限的用户仍能正常进入主界面。
            if (!_pendingMainViewModel.IsStartupReady)
            {
                throw new InvalidOperationException(_pendingMainViewModel.MotionStartupMessage);
            }
            mainWindow = new MainWindow(_userService, _recipeConfigService, _basicConfigService, _logService, _appConfigService);
            mainWindow.DataContext = _pendingMainViewModel;
            Application.Current.MainWindow = mainWindow;
            mainWindow.Show();
            _pendingMainViewModel = null; // 可见主窗口接管资源释放，不再由登录窗口清理。
            _allowClose = true;
            Close();
        }
        catch (Exception error)
        {
            _logService.Alarm("登录后准备主界面失败", "Login", exception: error);
            if (_isClosing) return;
            if (mainWindow is not null)
            {
                Application.Current.MainWindow = this;
                mainWindow.DataContext = null;
                mainWindow.Close();
            }
            try
            {
                await ReleasePendingMainAsync();
                _userService.SignOut();
                _logService.SetCurrentUser("SYSTEM");
                _viewModel.Password = string.Empty;
                _viewModel.ShowConfigurationError(error.Message);
            }
            catch (Exception cleanupError)
            {
                // 保留未退出的资源并禁止新登录，原生关闭入口可以再次尝试清理。
                _logService.Alarm("准备主界面失败后的回收失败", "Login", exception: cleanupError);
                MessageDialogService.ShowError(LanguageManager.GetString("Main_ShutdownRetry") + cleanupError.Message, owner: this);
            }
        }
        finally
        {
            if (!_isClosing) _viewModel.IsInitializing = _pendingMainViewModel is not null;
        }
    }

    /// <summary>释放尚未交给主窗口的资源，控制器已尝试释放后的异常沿用既有记录后退出策略。</summary>
    private async Task ReleasePendingMainAsync()
    {
        var pending = _pendingMainViewModel;
        if (pending is null) return;
        try
        {
            await pending.ShutdownMotionAsync();
        }
        catch (Exception error) when (pending.AreModulesReleased)
        {
            _logService.Alarm("登录阶段运控资源释放失败", "Login", exception: error);
        }
        if (!ReferenceEquals(_pendingMainViewModel, pending)) return;
        pending.Dispose();
        _pendingMainViewModel = null;
    }

    /// <summary>初始化期间关闭登录窗口，先取消连接并等待资源退出，防止后台继续显示主窗口。</summary>
    private async void OnClosingRequested(object? sender, System.ComponentModel.CancelEventArgs args)
    {
        if (args.Cancel || _allowClose) return;
        _isClosing = true;
        if (_pendingMainViewModel is null && _openingTask is not { IsCompleted: false }) return;
        args.Cancel = true;
        if (_closeInProgress) return;
        _closeInProgress = true;
        try
        {
            await ReleasePendingMainAsync();
            if (_openingTask is not null) await _openingTask;
            _allowClose = true;
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
        catch (Exception error)
        {
            _closeInProgress = false;
            _logService.Alarm("关闭登录阶段初始化资源失败", "Login", exception: error);
            MessageDialogService.ShowError(LanguageManager.GetString("Main_ShutdownRetry") + error.Message, owner: this);
        }
    }
}
