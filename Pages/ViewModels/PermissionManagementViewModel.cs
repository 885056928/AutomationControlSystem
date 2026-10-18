using System.Collections.ObjectModel;
using System.ComponentModel;
using Common.Logging;
using Common.Models;
using Common.Mvvm;
using Common.Security;
using Common.Services;
using Language.Services;

namespace Pages.ViewModels;

public sealed class PermissionManagementViewModel : ObservableObject, IDisposable
{
    public PermissionManagementViewModel(IUserService users, ILogService? log = null)
    {
        _users = users;
        _log = log;
        Roles = new ObservableCollection<UserRoleOption>(new[] { UserRole.Administrator, UserRole.Engineer, UserRole.Operator }
            .Where(users.CanConfigureRole).Select(role => new UserRoleOption(role)));
        SaveCommand = new RelayCommand(
            RequestSave,
            CanExecuteSave);
        ConfirmSaveCommand = new RelayCommand(
            Save,
            CanExecuteConfirmSave);
        CancelSaveCommand = new RelayCommand(CancelSave);
        DiscardCommand = new RelayCommand(
            Discard,
            CanExecuteDiscard);
        SelectedRole = Roles.FirstOrDefault();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

    private readonly IUserService _users;
    private readonly ILogService? _log;
    private readonly Dictionary<UserRole, Draft> _drafts = [];
    private UserRoleOption? _selectedRole;
    private string _statusKey = string.Empty;
    private bool _isConfirming;

    public ObservableCollection<UserRoleOption> Roles { get; }
    public ObservableCollection<PermissionItemViewModel> Permissions { get; } = [];
    public UserRoleOption? SelectedRole
    {
        get => _selectedRole;
        set
        {
            if (value is not null && !Roles.Contains(value)) return;
            if (!SetProperty(ref _selectedRole, value)) return;
            IsConfirming = false;
            LoadDraft();
            OnPropertyChanged(nameof(SelectedRoleName));
        }
    }
    public string SelectedRoleName => SelectedRole?.DisplayName ?? string.Empty;
    public bool HasChanges => SelectedRole is { } role && _drafts.TryGetValue(role.Role, out var draft) &&
        draft.Items.Any(item => draft.Original[item.Key] != item.IsAllowed);
    public bool HasAnyChanges => _drafts.Values.Any(draft => draft.Items.Any(item => draft.Original[item.Key] != item.IsAllowed));
    public bool CanSave => SelectedRole is { } role && _users.CanConfigureRole(role.Role) && HasChanges;
    public bool IsConfirming
    {
        get => _isConfirming;
        private set { if (SetProperty(ref _isConfirming, value)) ConfirmSaveCommand?.RaiseCanExecuteChanged(); }
    }
    public string StatusMessage => LanguageManager.GetString(string.IsNullOrEmpty(_statusKey)
        ? (HasAnyChanges ? "Permission_Unsaved" : "Permission_Ready") : _statusKey);

    private sealed record Draft(IReadOnlyDictionary<string, bool> Original, List<PermissionItemViewModel> Items);

    #endregion

    #region 命令

    public RelayCommand SaveCommand { get; }
    public RelayCommand ConfirmSaveCommand { get; }
    public RelayCommand CancelSaveCommand { get; }
    public RelayCommand DiscardCommand { get; }

    #endregion

    #region 方法

    /// <summary>进入当前角色权限草稿的保存确认状态。</summary>
    private void RequestSave(object? parameter) => IsConfirming = true;

    /// <summary>当前角色可配置且草稿存在修改时才允许请求保存。</summary>
    private bool CanExecuteSave(object? parameter) => CanSave;

    /// <summary>仍处于确认状态且当前草稿可保存时才允许提交。</summary>
    private bool CanExecuteConfirmSave(object? parameter) => IsConfirming && CanSave;

    /// <summary>退出保存确认状态，保留当前权限草稿。</summary>
    private void CancelSave(object? parameter) => IsConfirming = false;

    /// <summary>已选中角色且当前角色草稿存在修改时才允许放弃。</summary>
    private bool CanExecuteDiscard(object? parameter) => SelectedRole is not null && HasChanges;

    /// <summary>显示存在未保存权限修改的提示。</summary>
    public void ShowUnsavedWarning()
    {
        _statusKey = "Permission_Unsaved";
        OnPropertyChanged(nameof(StatusMessage));
    }

    /// <summary>按最新授权更新可配置角色与可授予权限，移除失去管理权限的草稿。</summary>
    public void RefreshAccess()
    {
        foreach (var role in Roles.Where(role => !_users.CanConfigureRole(role.Role)).ToList())
        {
            RemoveDraft(role.Role);
            Roles.Remove(role);
        }
        foreach (var role in new[] { UserRole.Administrator, UserRole.Engineer, UserRole.Operator })
            if (_users.CanConfigureRole(role) && Roles.All(option => option.Role != role)) Roles.Add(new UserRoleOption(role));
        foreach (var draft in _drafts.Values)
            foreach (var item in draft.Items) item.RefreshAccess(_users.HasPermission(item.Key));
        if (SelectedRole is null || !Roles.Contains(SelectedRole)) SelectedRole = Roles.FirstOrDefault();
        NotifyChanges();
    }

    /// <summary>载入所选角色的独立权限草稿，首次读取时保存原值并订阅条目变化。</summary>
    private void LoadDraft()
    {
        Permissions.Clear();
        if (SelectedRole is null) return;
        try
        {
            // 每个角色保留独立草稿，切换角色时不丢失尚未保存的勾选。
            if (!_drafts.TryGetValue(SelectedRole.Role, out var draft))
            {
                var grants = _users.GetRolePermissions(SelectedRole.Role);
                var items = PermissionCatalog.Features.Select(feature =>
                    new PermissionItemViewModel(feature, grants[feature.Key], _users.HasPermission(feature.Key))).ToList();
                draft = new Draft(grants, items);
                _drafts.Add(SelectedRole.Role, draft);
                foreach (var item in items) item.PropertyChanged += OnPermissionChanged;
            }
            foreach (var item in draft.Items) Permissions.Add(item);
            _statusKey = string.Empty;
        }
        catch (UserServiceException exception)
        {
            _statusKey = exception.ResourceKey;
        }
        catch (Exception exception)
        {
            _log?.Alarm("加载角色权限失败", "PermissionManagement", exception: exception);
            _statusKey = "Permission_LoadFailed";
        }
        NotifyChanges();
    }

    /// <summary>权限勾选变化后退出保存确认，清除旧反馈并更新修改状态。</summary>
    private void OnPermissionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(PermissionItemViewModel.IsAllowed)) return;
        IsConfirming = false;
        _statusKey = string.Empty;
        NotifyChanges();
    }

    /// <summary>确认修改项未被其他会话改变后保存当前角色权限，成功后重载草稿并记录操作。</summary>
    private void Save(object? parameter)
    {
        if (!IsConfirming || !CanSave || SelectedRole is null) return;
        try
        {
            var draft = _drafts[SelectedRole.Role];
            var latest = _users.GetRolePermissions(SelectedRole.Role);
            var changes = draft.Items.Where(item => draft.Original[item.Key] != item.IsAllowed)
                .ToDictionary(item => item.Key, item => item.IsAllowed);
            // 仅检查本次修改项，防止覆盖其他会话已保存的同项权限变更。
            if (changes.Keys.Any(key => latest[key] != draft.Original[key]))
            {
                _statusKey = "Permission_Conflict";
                return;
            }
            _users.SaveRolePermissions(SelectedRole.Role, changes);
            _log?.Operation("修改角色功能权限", "PermissionManagement", new { Role = SelectedRole.Role.ToString(), Changes = changes });
            RemoveDraft(SelectedRole.Role);
            LoadDraft();
            _statusKey = "Permission_Saved";
        }
        catch (UserServiceException exception)
        {
            _statusKey = exception.ResourceKey;
        }
        catch (Exception exception)
        {
            _log?.Alarm("保存角色权限失败", "PermissionManagement", exception: exception);
            _statusKey = "Permission_SaveFailed";
        }
        finally
        {
            IsConfirming = false;
            NotifyChanges();
        }
    }

    /// <summary>移除所选角色草稿并重新读取已保存权限，退出保存确认状态。</summary>
    private void Discard(object? parameter)
    {
        if (SelectedRole is null) return;
        RemoveDraft(SelectedRole.Role);
        IsConfirming = false;
        LoadDraft();
    }

    /// <summary>移除指定角色的草稿，并解除旧权限条目的变化订阅。</summary>
    private void RemoveDraft(UserRole role)
    {
        if (!_drafts.Remove(role, out var draft)) return;
        // 草稿被丢弃或替换后解除订阅，避免旧条目继续影响当前页面状态。
        foreach (var item in draft.Items) item.PropertyChanged -= OnPermissionChanged;
    }

    /// <summary>更新未保存修改、保存条件和状态提示的绑定及相关命令状态。</summary>
    private void NotifyChanges()
    {
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(HasAnyChanges));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(StatusMessage));
        SaveCommand.RaiseCanExecuteChanged();
        ConfirmSaveCommand.RaiseCanExecuteChanged();
        DiscardCommand.RaiseCanExecuteChanged();
    }

    /// <summary>刷新角色和所有草稿条目的本地化内容，以及当前角色名称和状态提示。</summary>
    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        foreach (var role in Roles) role.RefreshLocalization();
        foreach (var draft in _drafts.Values)
            foreach (var item in draft.Items) item.RefreshLocalization();
        OnPropertyChanged(nameof(SelectedRoleName));
        OnPropertyChanged(nameof(StatusMessage));
    }

    /// <summary>解除语言订阅并清除所有草稿条目的事件订阅。</summary>
    public void Dispose()
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
        foreach (var role in _drafts.Keys.ToList()) RemoveDraft(role);
    }

    #endregion
}
