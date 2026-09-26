using System.Windows.Input;
using Language.Services;
using Main.Services;

namespace Main.ViewModels;

public sealed class LoginViewModel : ObservableObject
{
    private readonly IAuthenticationService _authenticationService;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _errorMessage = string.Empty;

    public LoginViewModel()
        : this(new AuthenticationService())
    {
    }

    public LoginViewModel(IAuthenticationService authenticationService)
    {
        _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
        LoginCommand = new RelayCommand(_ => Login());
    }

    public event EventHandler<LoginSucceededEventArgs>? LoginSucceeded;

    public string Username
    {
        get => _username;
        set
        {
            if (SetProperty(ref _username, value))
            {
                ClearError();
            }
        }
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

    private void Login()
    {
        ErrorMessage = string.Empty;
        var username = Username.Trim();

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(Password))
        {
            ErrorMessage = LanguageManager.GetString("Login_ErrorRequired");
            return;
        }

        if (!_authenticationService.Authenticate(username, Password))
        {
            Password = string.Empty;
            ErrorMessage = LanguageManager.GetString("Login_ErrorInvalid");
            return;
        }

        LoginSucceeded?.Invoke(this, new LoginSucceededEventArgs(username));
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
