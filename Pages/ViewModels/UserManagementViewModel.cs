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
    public UserManagementViewModel(IUserService userService, string currentLoginName, ILogService? logService = null)
    {
        _userService = userService;
        _logService = logService;
        _currentLoginName = currentLoginName;
        RoleOptions = new List<UserRoleOption>
        {
            new UserRoleOption(UserRole.Developer),
            new UserRoleOption(UserRole.Administrator),
            new UserRoleOption(UserRole.Engineer),
            new UserRoleOption(UserRole.Operator)
        }.Where(option => _userService.CanManageRole(option.Role)).ToList();
        _selectedRole = RoleOptions.LastOrDefault();

        NewUserCommand = new RelayCommand(
            ClearEditor,
            CanExecuteNewUser);
        AddUserCommand = new RelayCommand(
            AddUser,
            CanExecuteAddUser);
        UpdateUserCommand = new RelayCommand(
            UpdateUser,
            CanExecuteUpdateUser);
        DeleteUserCommand = new RelayCommand(
            DeleteUser,
            CanExecuteDeleteUser);

        ReloadUsers();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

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

    public ObservableCollection<UserItemViewModel> Users { get; } = [];

    public IReadOnlyList<UserRoleOption> RoleOptions { get; private set; }

    public UserItemViewModel? SelectedUser
    {
        get => _selectedUser;
        set
        {
            if (SetProperty(ref _selectedUser, value))
            {
                PopulateEditor(value);
                RefreshAccess();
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
        set { if (SetProperty(ref _selectedRole, value)) RefreshAccess(); }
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
    public bool CanManageUsers => _userService.HasPermission("UserManagement");
    public bool CanEditRole => SelectedUser?.Account.Role != UserRole.Developer;
    public bool CanEditPassword => SelectedRole?.Role != UserRole.Developer && SelectedUser?.Account.Role != UserRole.Developer;
    public bool CanEditSelected => SelectedUser is { } user && _userService.CanManageRole(user.Account.Role)
        && SelectedRole is { } role && _userService.CanManageRole(role.Role);

    #endregion

    #region 命令

    public ICommand NewUserCommand { get; }

    public ICommand AddUserCommand { get; }

    public ICommand UpdateUserCommand { get; }

    public ICommand DeleteUserCommand { get; }

    #endregion

    #region 方法

    private bool CanExecuteNewUser(object? parameter) => CanManageUsers;

    private bool CanExecuteAddUser(object? parameter) => SelectedRole is { } role && _userService.CanManageRole(role.Role);

    private bool CanExecuteUpdateUser(object? parameter) => CanEditSelected;

    private bool CanExecuteDeleteUser(object? parameter) => CanEditSelected && SelectedUser?.Account.Id != _userService.CurrentUser?.Id;

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(CanManageUsers));
        OnPropertyChanged(nameof(CanEditSelected));
        OnPropertyChanged(nameof(CanEditPassword));
        OnPropertyChanged(nameof(CanEditRole));
        if (!CanEditPassword) Password = string.Empty;
        foreach (var command in new[] { NewUserCommand, AddUserCommand, UpdateUserCommand, DeleteUserCommand })
            (command as RelayCommand)?.RaiseCanExecuteChanged();
    }

    public void RefreshAuthorization()
    {
        var previousRole = _selectedRole?.Role;
        RoleOptions = new[] { UserRole.Developer, UserRole.Administrator, UserRole.Engineer, UserRole.Operator }
            .Where(_userService.CanManageRole).Select(role => new UserRoleOption(role)).ToList();
        OnPropertyChanged(nameof(RoleOptions));
        _selectedRole = RoleOptions.FirstOrDefault(option => option.Role == previousRole) ?? RoleOptions.LastOrDefault();
        OnPropertyChanged(nameof(SelectedRole));
        // 权限刷新时保留仍可管理用户的未保存输入；目标用户超出管理范围时才清空编辑区。
        if (SelectedUser is { } selected && !_userService.CanManageRole(
                _userService.GetUsers().FirstOrDefault(user => user.Id == selected.Account.Id)?.Role ?? selected.Account.Role))
            ClearEditor();
        var selectedId = SelectedUser?.Account.Id;
        ReloadUsers();
        _selectedUser = Users.FirstOrDefault(user => user.Account.Id == selectedId);
        OnPropertyChanged(nameof(SelectedUser));
        RefreshAccess();
    }

    public void Dispose()
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    private void AddUser(object? parameter)
    {
        try
        {
            _userService.AddUser(LoginName, DisplayName, SelectedRole?.Role ?? UserRole.Operator, Password);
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

    private void UpdateUser(object? parameter)
    {
        try
        {
            if (SelectedUser is null)
            {
                SetStatus("User_ErrorNotFound");
                return;
            }

            var selectedId = SelectedUser.Account.Id;
            _userService.UpdateUser(
                selectedId,
                LoginName,
                DisplayName,
                SelectedRole?.Role ?? UserRole.Operator,
                IsEnabled,
                Password);
            _logService?.Operation("修改用户", "UserManagement", new { UserId = selectedId, LoginName, DisplayName, Role = SelectedRole?.Role, IsEnabled });
            SetStatus("User_StatusUpdated");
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

    private void DeleteUser(object? parameter)
    {
        try
        {
            if (SelectedUser is null)
            {
                SetStatus("User_ErrorNotFound");
                return;
            }

            if (SelectedUser.Account.Id == _userService.CurrentUser?.Id)
            {
                SetStatus("User_ErrorCannotDeleteSelf");
                return;
            }

            var target = SelectedUser.Account;
            _userService.DeleteUser(target.Id);
            _logService?.Operation("删除用户", "UserManagement", new { UserId = target.Id, target.LoginName });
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
        foreach (var user in _userService.GetUsers().Where(user => _userService.CanManageRole(user.Role)))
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
        SelectedRole = RoleOptions.FirstOrDefault(option => option.Role == user.Account.Role);
        IsEnabled = user.Account.IsEnabled;
        Password = string.Empty;
    }

    private void ClearEditor(object? parameter = null)
    {
        SelectedUser = null;
        LoginName = string.Empty;
        DisplayName = string.Empty;
        Password = string.Empty;
        SelectedRole = RoleOptions.LastOrDefault();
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

    #endregion
}
