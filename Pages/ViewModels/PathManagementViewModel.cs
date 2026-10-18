using System.IO;
using Common.Logging;
using Common.Mvvm;
using Common.Services;
using Language.Services;

namespace Pages.ViewModels;

public sealed class PathManagementViewModel : ObservableObject, IDisposable
{
    public PathManagementViewModel(AppConfigService? config, IUserService users, ILogService? logs = null)
    {
        _config = config;
        _users = users;
        _logs = logs;
        SaveCommand = new RelayCommand(
            Save,
            CanExecuteEdit);
        CancelCommand = new RelayCommand(Cancel);
        BrowseCommand = new RelayCommand(
            Browse,
            CanExecuteEdit);
        Reload();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

    private readonly AppConfigService? _config;
    private readonly IUserService _users;
    private readonly ILogService? _logs;
    private string _softwarePath = string.Empty;
    private string _machinePath = string.Empty;
    private string _recipePath = string.Empty;
    private string _logPath = string.Empty;
    private string? _statusKey;

    public event Action? PathsSaved;
    public bool CanEdit => _config is not null && _users.HasPermission("PathManagement");
    public string SoftwarePath { get => _softwarePath; set => SetProperty(ref _softwarePath, value); }
    public string MachinePath { get => _machinePath; set => SetProperty(ref _machinePath, value); }
    public string RecipePath { get => _recipePath; set => SetProperty(ref _recipePath, value); }
    public string LogPath { get => _logPath; set => SetProperty(ref _logPath, value); }
    public string StatusMessage => _statusKey is null ? string.Empty : LanguageManager.GetString(_statusKey);

    #endregion

    #region 命令

    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand BrowseCommand { get; }

    #endregion

    #region 方法

    /// <summary>配置服务可用且当前用户具备路径管理权限时才允许保存或浏览路径。</summary>
    private bool CanExecuteEdit(object? parameter) => CanEdit;

    /// <summary>恢复已保存的路径并显示取消编辑的状态提示。</summary>
    private void Cancel(object? parameter)
    {
        Reload();
        _statusKey = "Path_Cancelled";
        NotifyStatus();
    }

    /// <summary>从当前配置加载软件、设备、配方和日志路径到编辑区。</summary>
    private void Reload()
    {
        SoftwarePath = _config?.ConfigPath ?? string.Empty;
        MachinePath = _config?.MachineConfigPath ?? string.Empty;
        RecipePath = _config?.RecipeConfigPath ?? string.Empty;
        LogPath = _config is null ? string.Empty : AppConfigService.ResolvePath(_config.Current.LogDirectory);
    }

    /// <summary>校验并保存路径，先切换日志目录；持久化失败时尝试回滚，成功后通知订阅方。</summary>
    private void Save(object? parameter)
    {
        if (!CanEdit) { _statusKey = "Permission_Denied"; NotifyStatus(); return; }
        var previousLogOptions = _logs?.Options;
        var logChanged = false;
        try
        {
            _config!.ValidatePaths(SoftwarePath, MachinePath, RecipePath, LogPath);
            // 先确认新日志目录可用；路径持久化失败时恢复原日志选项，避免两边状态不一致。
            var targetLogPath = AppConfigService.ResolvePath(LogPath);
            if (_logs is not null && !string.Equals(_logs.LogRootDirectory, targetLogPath, StringComparison.OrdinalIgnoreCase))
            {
                _logs.ApplyOptions(new LogStorageOptions(targetLogPath, _config!.Current.LogRetentionDays, _config.Current.LogMaxSizeMb));
                logChanged = true;
            }
            _config!.SavePaths(SoftwarePath, MachinePath, RecipePath, LogPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (logChanged && previousLogOptions is not null)
            {
                try
                {
                    _logs!.ApplyOptions(previousLogOptions);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    _statusKey = "Path_LogRestoreFailed";
                    NotifyStatus();
                    return;
                }
            }
            _statusKey = exception is ArgumentException or NotSupportedException ? "Path_Invalid" : "Path_SaveFailed";
            NotifyStatus();
            return;
        }
        Reload();
        _statusKey = "Path_Saved";
        NotifyStatus();
        PathsSaved?.Invoke();
    }

    /// <summary>按命令参数选择日志目录或相应 JSON 文件，并仅更新对应的路径输入。</summary>
    private void Browse(object? parameter)
    {
        if (!CanEdit) return;
        var key = parameter?.ToString();
        if (key == "Log")
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = LanguageManager.GetString("Path_Log"), Multiselect = false };
            if (dialog.ShowDialog() == true) LogPath = dialog.FolderName;
            return;
        }
        var path = key switch { "Software" => SoftwarePath, "Machine" => MachinePath, "Recipe" => RecipePath, _ => null };
        if (path is null) return;
        var fileDialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = LanguageManager.GetString("Path_SelectFile"), Filter = "JSON (*.json)|*.json",
            FileName = Path.GetFileName(path), DefaultExt = ".json", AddExtension = true, OverwritePrompt = false
        };
        if (fileDialog.ShowDialog() != true) return;
        switch (key)
        {
            case "Software": SoftwarePath = fileDialog.FileName; break;
            case "Machine": MachinePath = fileDialog.FileName; break;
            case "Recipe": RecipePath = fileDialog.FileName; break;
        }
    }

    /// <summary>刷新编辑权限及命令状态，失去权限时恢复已保存路径并显示提示。</summary>
    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(CanEdit));
        SaveCommand.RaiseCanExecuteChanged();
        BrowseCommand.RaiseCanExecuteChanged();
        if (!CanEdit) { Reload(); _statusKey = "Permission_Denied"; NotifyStatus(); }
    }

    /// <summary>通知界面重新读取当前状态资源键对应的提示。</summary>
    private void NotifyStatus() => OnPropertyChanged(nameof(StatusMessage));
    /// <summary>语言切换后更新当前路径操作的状态提示。</summary>
    private void OnLanguageChanged(object? sender, EventArgs args) => NotifyStatus();
    /// <summary>解除语言变化订阅，避免已退出页面继续响应更新。</summary>
    public void Dispose() => LanguageManager.LanguageChanged -= OnLanguageChanged;

    #endregion
}
