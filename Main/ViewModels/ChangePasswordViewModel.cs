using System.Windows.Input;
using Common.Logging;
using Common.Mvvm;
using Common.Services;
using Language.Services;

namespace Main.ViewModels;

public sealed class ChangePasswordViewModel : ObservableObject
{
    #region 属性

    private readonly IUserService _userService;
    private readonly ILogService? _logService;
    private string _currentPassword = string.Empty;
    private string _newPassword = string.Empty;
    private string _confirmPassword = string.Empty;
    private string _errorMessage = string.Empty;

    public event Action<bool>? CloseRequested;

    public string CurrentPassword
    {
        get => _currentPassword;
        set { if (SetProperty(ref _currentPassword, value)) ClearError(); }
    }

    public string NewPassword
    {
        get => _newPassword;
        set { if (SetProperty(ref _newPassword, value)) ClearError(); }
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set { if (SetProperty(ref _confirmPassword, value)) ClearError(); }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    #endregion

    #region 命令

    public ICommand ChangeCommand { get; }

    public ICommand CancelCommand { get; }

    #endregion

    #region 方法

    public ChangePasswordViewModel(IUserService userService, ILogService? logService = null)
    {
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
        _logService = logService;
        ChangeCommand = new RelayCommand(_ => Change());
        CancelCommand = new RelayCommand(_ => CloseRequested?.Invoke(false));
    }

    private void Change()
    {
        ErrorMessage = string.Empty;
        if (string.IsNullOrWhiteSpace(CurrentPassword) || string.IsNullOrWhiteSpace(NewPassword))
        {
            ErrorMessage = LanguageManager.GetString("Login_ErrorRequired");
            return;
        }

        if (!string.Equals(NewPassword, ConfirmPassword, StringComparison.Ordinal))
        {
            ErrorMessage = LanguageManager.GetString("User_ErrorPasswordMismatch");
            return;
        }

        try
        {
            _userService.ChangePassword(CurrentPassword, NewPassword);
            _logService?.Operation("首次登录修改密码", "ChangePassword");
            CloseRequested?.Invoke(true);
        }
        catch (UserServiceException exception)
        {
            ErrorMessage = LanguageManager.GetString(exception.ResourceKey);
        }
        catch (Exception exception)
        {
            _logService?.Alarm("修改密码失败", "ChangePassword", exception: exception);
            ErrorMessage = LanguageManager.GetString("User_ErrorPasswordChangeFailed");
        }
    }

    private void ClearError()
    {
        if (HasError) ErrorMessage = string.Empty;
    }

    #endregion
}
