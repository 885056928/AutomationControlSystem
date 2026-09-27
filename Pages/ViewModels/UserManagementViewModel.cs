using Common.Mvvm;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Language.Services;
using Common.Models;
using Common.Services;
using Common.Logging;

namespace Pages.ViewModels;

public sealed class UserManagementViewModel : ObservableObject
{
    private readonly IUserService _userService;
    private readonly ILogService? _logService;
    private readonly string _currentLoginName;
    private UserItemViewModel? _selectedUser;
    private string _loginName = string.Empty;
    private string _displayName = string.Empty;
    private string _password = string.Empty;
    private UserRoleOption? _selectedRole;
    private bool _isEnabled = true;
    private string _statusKey = string.Empty;

    public UserManagementViewModel(IUserService userService, string currentLoginName, ILogService? logService = null)
    {
        _userService = userService;
        _logService = logService;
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

    public ObservableCollection<UserItemViewModel> Users { get; } = [];

    public IReadOnlyList<UserRoleOption> RoleOptions { get; }

    public UserItemViewModel? SelectedUser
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
            _logService?.Operation("新增用户", "UserManagement", new { LoginName, DisplayName, Role = SelectedRole?.Role });
            _logService?.Operation("新增用户", "UserManagement", new { LoginName, DisplayName, Role = SelectedRole?.Role });
            SetStatus("User_StatusAdded");
            ReloadUsers();
            ClearEditor();
        }
        catch (UserServiceException exception)
        {
            _logService?.Operation("用户管理操作失败", "UserManagement", new { Error = exception.ResourceKey });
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
                SelectedUser.Account.Id,
                LoginName,
                DisplayName,
                SelectedRole?.Role ?? UserRole.Operator,
                IsEnabled,
                Password);
            _logService?.Operation("修改用户", "UserManagement", new { UserId = SelectedUser.Account.Id, LoginName, DisplayName, Role = SelectedRole?.Role, IsEnabled });
            SetStatus("User_StatusUpdated");
            var selectedId = SelectedUser.Account.Id;
            ReloadUsers();
            SelectedUser = Users.FirstOrDefault(user => user.Account.Id == selectedId);
            Password = string.Empty;
        }
        catch (UserServiceException exception)
        {
            _logService?.Operation("用户管理操作失败", "UserManagement", new { Error = exception.ResourceKey });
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

            if (string.Equals(SelectedUser.Account.LoginName, _currentLoginName, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("User_ErrorCannotDeleteSelf");
                return;
            }

            _logService?.Operation("删除用户", "UserManagement", new { UserId = SelectedUser.Account.Id, LoginName = SelectedUser.Account.LoginName });
            _userService.DeleteUser(SelectedUser.Account.Id);
            SetStatus("User_StatusDeleted");
            ReloadUsers();
            ClearEditor();
        }
        catch (UserServiceException exception)
        {
            _logService?.Operation("用户管理操作失败", "UserManagement", new { Error = exception.ResourceKey });
            SetStatus(exception.ResourceKey);
        }
    }

    private void ReloadUsers()
    {
        Users.Clear();
        foreach (var user in _userService.GetUsers())
        {
            Users.Add(new UserItemViewModel(user));
        }
    }

    private void PopulateEditor(UserItemViewModel? user)
    {
        if (user is null)
        {
            return;
        }

        LoginName = user.Account.LoginName;
        DisplayName = user.Account.DisplayName;
        SelectedRole = RoleOptions.FirstOrDefault(option => option.Role == user.Account.Role) ?? RoleOptions[0];
        IsEnabled = user.Account.IsEnabled;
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
