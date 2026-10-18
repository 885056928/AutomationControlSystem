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

    /// <summary>具备用户管理权限时才允许清空编辑区以新增用户。</summary>
    private bool CanExecuteNewUser(object? parameter) => CanManageUsers;

    /// <summary>已选中且允许管理目标角色时才允许新增用户。</summary>
    private bool CanExecuteAddUser(object? parameter) => SelectedRole is { } role && _userService.CanManageRole(role.Role);

    /// <summary>所选用户及目标角色都处于当前用户可管理范围时才允许修改。</summary>
    private bool CanExecuteUpdateUser(object? parameter) => CanEditSelected;

    /// <summary>所选用户可管理且不是当前登录账号时才允许删除。</summary>
    private bool CanExecuteDeleteUser(object? parameter) => CanEditSelected && SelectedUser?.Account.Id != _userService.CurrentUser?.Id;

    /// <summary>更新用户编辑权限和命令状态，不允许编辑密码时立即清空密码输入。</summary>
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

    /// <summary>按最新授权重建角色和用户列表，保留仍可管理用户的未保存输入。</summary>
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

    /// <summary>解除语言变化订阅，避免已退出页面继续加载用户列表。</summary>
    public void Dispose()
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    /// <summary>按编辑区输入新增用户并记录操作，成功后刷新列表并清空编辑区。</summary>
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

    /// <summary>保存所选用户的编辑内容并记录操作，重新选中更新后的账号并清空密码。</summary>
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

    /// <summary>禁止删除当前登录账号，删除所选用户成功后记录操作并清空编辑区。</summary>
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

    /// <summary>重新加载当前用户有权管理的账号到用户列表。</summary>
    private void ReloadUsers()
    {
        Users.Clear();
        foreach (var user in _userService.GetUsers().Where(user => _userService.CanManageRole(user.Role)))
        {
            Users.Add(new UserItemViewModel(user));
        }
    }

    /// <summary>将选中账号的信息填入编辑区，密码始终以空输入开始。</summary>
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

    /// <summary>清空账号选择和编辑输入，恢复默认可管理角色与启用状态。</summary>
    private void ClearEditor(object? parameter = null)
    {
        SelectedUser = null;
        LoginName = string.Empty;
        DisplayName = string.Empty;
        Password = string.Empty;
        SelectedRole = RoleOptions.LastOrDefault();
        IsEnabled = true;
    }

    /// <summary>设置用户操作状态资源键，并通知状态内容及可见性更新。</summary>
    private void SetStatus(string statusKey)
    {
        _statusKey = statusKey;
        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(HasStatus));
    }

    /// <summary>刷新可选角色的本地化名称、用户列表和操作状态提示。</summary>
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
