using Common.Mvvm;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Language.Services;
using Common.Models;
using Common.Services;
using Common.Logging;

namespace Main.ViewModels;

public sealed class LoginViewModel : ObservableObject
{
    public LoginViewModel(IUserService userService)
        : this(new AuthenticationService(userService), userService, null)
    {
    }

    public LoginViewModel(IAuthenticationService authenticationService, IUserService userService)
        : this(authenticationService, userService, null)
    {
    }

    public LoginViewModel(IUserService userService, ILogService? logService)
        : this(new AuthenticationService(userService), userService, logService)
    {
    }

    public LoginViewModel(
        IAuthenticationService authenticationService,
        IUserService userService,
        ILogService? logService)
    {
        _logService = logService;
        _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
        LoginCommand = new RelayCommand(
            ExecuteLogin,
            CanExecuteLogin);
        CloseStartupAlarmCommand = new RelayCommand(
            ExecuteCloseStartupAlarm);
        LoadUsers();
    }

    #region 属性

    private readonly IAuthenticationService _authenticationService;
    private readonly IUserService _userService;
    private readonly ILogService? _logService;
    private UserAccount? _selectedUser;
    private string _password = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isInitializing;
    private bool _isStartupAlarmOpen;

    public event EventHandler<LoginSucceededEventArgs>? LoginSucceeded;

    public ObservableCollection<UserAccount> Users { get; } = [];

    public UserAccount? SelectedUser
    {
        get => _selectedUser;
        set
        {
            if (SetProperty(ref _selectedUser, value))
            {
                ClearError();
            }
        }
    }

    public string Username
    {
        get => SelectedUser?.LoginName ?? string.Empty;
        set => SelectedUser = Users.FirstOrDefault(
            user => string.Equals(user.LoginName, value, StringComparison.OrdinalIgnoreCase));
    }

    public string Password
    {
        get => _password;
        set
        {
            if (SetProperty(ref _password, value))
            {
                ClearError();
            }
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    /// <summary>登录成功后正在准备主界面，仅阻止重复认证，不显示初始化等待提示。</summary>
    public bool IsInitializing
    {
        get => _isInitializing;
        set
        {
            if (SetProperty(ref _isInitializing, value))
            {
                (LoginCommand as RelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    /// <summary>启动连接或主界面准备失败时显示可确认的错误弹窗，确认后允许重新登录。</summary>
    public bool IsStartupAlarmOpen
    {
        get => _isStartupAlarmOpen;
        private set
        {
            if (SetProperty(ref _isStartupAlarmOpen, value))
                (LoginCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    #endregion

    #region 命令

    public ICommand LoginCommand { get; }
    public ICommand CloseStartupAlarmCommand { get; }

    #endregion

    #region 方法

    /// <summary>加载可用登录账户并默认选择首项，读取失败时显示登录错误。</summary>
    private void LoadUsers()
    {
        try
        {
            Users.Clear();
            foreach (var user in _userService.GetUsers().Where(user => user.IsEnabled))
            {
                Users.Add(user);
            }

            SelectedUser = Users.FirstOrDefault();
        }
        catch (Exception exception)
        {
            _logService?.Alarm("加载用户列表失败", "Login", exception: exception);
            ErrorMessage = LanguageManager.GetString("Login_ErrorUserLoad");
        }
    }

    /// <summary>校验所选账户和密码，通过认证后记录当前用户并通知登录成功。</summary>
    private void ExecuteLogin(object? parameter)
    {
        if (!CanExecuteLogin(parameter)) return;
        ErrorMessage = string.Empty;

        if (SelectedUser is null || string.IsNullOrWhiteSpace(Password))
        {
            _logService?.Operation("登录校验失败：必填项为空", "Login", new { Username = SelectedUser?.LoginName });
            ErrorMessage = LanguageManager.GetString("Login_ErrorRequired");
            return;
        }

        if (!_authenticationService.Authenticate(SelectedUser.LoginName, Password))
        {
            _logService?.Operation("登录失败：用户名或密码错误", "Login", new { Username = SelectedUser.LoginName });
            Password = string.Empty;
            ErrorMessage = LanguageManager.GetString("Login_ErrorInvalid");
            return;
        }

        _logService?.SetCurrentUser(SelectedUser.LoginName);
        _logService?.Operation("用户登录成功", "Login", new { Username = SelectedUser.LoginName });
        LoginSucceeded?.Invoke(this, new LoginSucceededEventArgs(SelectedUser.LoginName));
    }

    /// <summary>准备主界面期间不接受重复登录，直接调用命令同样受此限制。</summary>
    private bool CanExecuteLogin(object? parameter) => !IsInitializing && !IsStartupAlarmOpen;

    /// <summary>主界面配置或初始化失败时保持登录页可恢复，并显示实际错误原因。</summary>
    public void ShowConfigurationError(string message)
    {
        ErrorMessage = message;
        // 连接失败仍停留在登录页，确认前禁止重复认证，避免重复创建控制器连接。
        IsStartupAlarmOpen = true;
    }

    private void ExecuteCloseStartupAlarm(object? parameter)
    {
        IsStartupAlarmOpen = false;
    }

    /// <summary>用户修改登录信息时清除已有错误提示。</summary>
    private void ClearError()
    {
        if (HasError)
        {
            ErrorMessage = string.Empty;
        }
    }

    #endregion
}

public sealed class LoginSucceededEventArgs : EventArgs
{
    public LoginSucceededEventArgs(string username)
    {
        Username = username;
    }

    public string Username { get; }
}
