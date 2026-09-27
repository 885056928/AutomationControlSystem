using Common.Mvvm;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Language.Services;
using Common.Models;
using Common.Services;

namespace Windows.ViewModels;

public sealed class LoginViewModel : ObservableObject
{
    private readonly IAuthenticationService _authenticationService;
    private readonly IUserService _userService;
    private UserAccount? _selectedUser;
    private string _password = string.Empty;
    private string _errorMessage = string.Empty;

    public LoginViewModel(IUserService userService)
        : this(new AuthenticationService(userService), userService)
    {
    }

    public LoginViewModel(IAuthenticationService authenticationService, IUserService userService)
    {
        _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
        LoginCommand = new RelayCommand(_ => Login());
        LoadUsers();
    }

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

    public ICommand LoginCommand { get; }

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
        catch
        {
            ErrorMessage = LanguageManager.GetString("Login_ErrorUserLoad");
        }
    }

    private void Login()
    {
        ErrorMessage = string.Empty;

        if (SelectedUser is null || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = LanguageManager.GetString("Login_ErrorRequired");
            return;
        }

        if (!_authenticationService.Authenticate(SelectedUser.LoginName, Password))
        {
            Password = string.Empty;
            ErrorMessage = LanguageManager.GetString("Login_ErrorInvalid");
            return;
        }

        LoginSucceeded?.Invoke(this, new LoginSucceededEventArgs(SelectedUser.LoginName));
    }

    private void ClearError()
    {
        if (HasError)
        {
            ErrorMessage = string.Empty;
        }
    }
}

public sealed class LoginSucceededEventArgs : EventArgs
{
    public LoginSucceededEventArgs(string username)
    {
        Username = username;
    }

    public string Username { get; }
}
