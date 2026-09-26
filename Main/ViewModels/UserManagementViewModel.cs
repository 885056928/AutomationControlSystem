using System.Collections.ObjectModel;
using System.Windows.Input;
using Language.Services;
using Main.Models;
using Main.Services;

namespace Main.ViewModels;

public sealed class UserManagementViewModel : ObservableObject
{
    private readonly IUserService _userService;
    private readonly string _currentLoginName;
    private UserAccount? _selectedUser;
    private string _loginName = string.Empty;
    private string _displayName = string.Empty;
    private string _password = string.Empty;
    private UserRoleOption? _selectedRole;
    private bool _isEnabled = true;
    private string _statusKey = string.Empty;

    public UserManagementViewModel(IUserService userService, string currentLoginName)
    {
        _userService = userService;
        _currentLoginName = currentLoginName;
        RoleOptions =
        [
            new UserRoleOption(UserRole.Administrator),
            new UserRoleOption(UserRole.Engineer),
            new UserRoleOption(UserRole.Operator)
        ];
        _selectedRole = RoleOptions[0];

        NewUserCommand = new RelayCommand(_ => ClearEditor());
        AddUserCommand = new RelayCommand(_ => AddUser());
        UpdateUserCommand = new RelayCommand(_ => UpdateUser());
        DeleteUserCommand = new RelayCommand(_ => DeleteUser());

        ReloadUsers();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<UserAccount> Users { get; } = [];

    public IReadOnlyList<UserRoleOption> RoleOptions { get; }

    public UserAccount? SelectedUser
    {
        get => _selectedUser;
        set
        {
            if (SetProperty(ref _selectedUser, value))
            {
                PopulateEditor(value);
            }
        }
    }

    public string LoginName
    {
        get => _loginName;
        set => SetProperty(ref _loginName, value);
    }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public UserRoleOption? SelectedRole
    {
        get => _selectedRole;
        set => SetProperty(ref _selectedRole, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public string StatusMessage => string.IsNullOrEmpty(_statusKey)
        ? string.Empty
        : LanguageManager.GetString(_statusKey);

    public bool HasStatus => !string.IsNullOrEmpty(StatusMessage);

    public ICommand NewUserCommand { get; }

    public ICommand AddUserCommand { get; }

    public ICommand UpdateUserCommand { get; }

    public ICommand DeleteUserCommand { get; }

    public void Dispose()
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    private void AddUser()
    {
        try
        {
            _userService.AddUser(LoginName, DisplayName, SelectedRole?.Role ?? UserRole.Operator, Password);
            SetStatus("User_StatusAdded");
            ReloadUsers();
            ClearEditor();
        }
        catch (UserServiceException exception)
        {
            SetStatus(exception.ResourceKey);
        }
    }

    private void UpdateUser()
    {
        try
        {
            if (SelectedUser is null)
            {
                SetStatus("User_ErrorNotFound");
                return;
            }

            _userService.UpdateUser(
                SelectedUser.Id,
                LoginName,
                DisplayName,
                SelectedRole?.Role ?? UserRole.Operator,
                IsEnabled,
                Password);
            SetStatus("User_StatusUpdated");
            var selectedId = SelectedUser.Id;
            ReloadUsers();
            SelectedUser = Users.FirstOrDefault(user => user.Id == selectedId);
            Password = string.Empty;
        }
        catch (UserServiceException exception)
        {
            SetStatus(exception.ResourceKey);
        }
    }

    private void DeleteUser()
    {
        try
        {
            if (SelectedUser is null)
            {
                SetStatus("User_ErrorNotFound");
                return;
            }

            if (string.Equals(SelectedUser.LoginName, _currentLoginName, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("User_ErrorCannotDeleteSelf");
                return;
            }

            _userService.DeleteUser(SelectedUser.Id);
            SetStatus("User_StatusDeleted");
            ReloadUsers();
            ClearEditor();
        }
        catch (UserServiceException exception)
        {
            SetStatus(exception.ResourceKey);
        }
    }

    private void ReloadUsers()
    {
        Users.Clear();
        foreach (var user in _userService.GetUsers())
        {
            Users.Add(user);
        }
    }

    private void PopulateEditor(UserAccount? user)
    {
        if (user is null)
        {
            return;
        }

        LoginName = user.LoginName;
        DisplayName = user.DisplayName;
        SelectedRole = RoleOptions.FirstOrDefault(option => option.Role == user.Role) ?? RoleOptions[0];
        IsEnabled = user.IsEnabled;
        Password = string.Empty;
    }

    private void ClearEditor()
    {
        SelectedUser = null;
        LoginName = string.Empty;
        DisplayName = string.Empty;
        Password = string.Empty;
        SelectedRole = RoleOptions[0];
        IsEnabled = true;
    }

    private void SetStatus(string statusKey)
    {
        _statusKey = statusKey;
        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(HasStatus));
    }

    private void OnLanguageChanged(object? sender, EventArgs eventArgs)
    {
        foreach (var option in RoleOptions)
        {
            option.RefreshLocalization();
        }

        ReloadUsers();
        OnPropertyChanged(nameof(StatusMessage));
    }
}
