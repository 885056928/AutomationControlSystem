using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using Common.Logging;
using Common.Mvvm;
using Common.Services;
using Language.Services;

namespace Pages.ViewModels;

public sealed class LogManagementViewModel : ObservableObject, IDisposable
{
    public LogManagementViewModel(ILogService? logService, AppConfigService? appConfigService = null, IUserService? users = null)
    {
        _users = users;
        _logService = logService;
        _appConfigService = appConfigService;
        Categories =
        [
            new LogCategoryOption(LogCategory.Operation),
            new LogCategoryOption(LogCategory.Alarm),
            new LogCategoryOption(LogCategory.Debug),
            new LogCategoryOption(LogCategory.Communication),
            new LogCategoryOption(LogCategory.Process)
        ];

        _selectedCategory = Categories[0];
        RefreshCommand = new RelayCommand(
            Refresh,
            CanExecuteViewLogs);
        OpenLogFolderCommand = new RelayCommand(
            OpenLogFolder,
            CanExecuteViewLogs);
        SaveSettingsCommand = new RelayCommand(
            SaveSettings,
            CanExecuteSaveSettings);
        LoadSettings();
        LanguageManager.LanguageChanged += OnLanguageChanged;
        Refresh();
    }

    #region 属性

    private readonly ILogService? _logService;
    private readonly AppConfigService? _appConfigService;
    private readonly IUserService? _users;
    private LogCategoryOption _selectedCategory;
    private DateTime _selectedDate = DateTime.Today;
    private string _statusMessage = string.Empty;
    private string _logDirectory = "Logs";
    private int _logRetentionDays = LogStorageOptions.DefaultRetentionDays;
    private int _logMaxSizeMb = LogStorageOptions.DefaultMaxSizeMb;

    public ObservableCollection<LogEntry> Logs { get; } = [];
    public bool CanViewLogs => _users?.HasPermission("LogManagement") == true;
    public bool CanEditSettings => CanViewLogs && _users?.HasPermission("LogSettings") == true;

    public IReadOnlyList<LogCategoryOption> Categories { get; }

    public LogCategoryOption SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (SetProperty(ref _selectedCategory, value))
            {
                Refresh();
            }
        }
    }

    public DateTime SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (SetProperty(ref _selectedDate, value))
            {
                Refresh();
            }
        }
    }

    public string LogDirectory
    {
        get => _logDirectory;
        set => SetProperty(ref _logDirectory, value);
    }

    public int LogRetentionDays
    {
        get => _logRetentionDays;
        set => SetProperty(ref _logRetentionDays, value);
    }

    public int LogMaxSizeMb
    {
        get => _logMaxSizeMb;
        set => SetProperty(ref _logMaxSizeMb, value);
    }

    public string ResolvedLogDirectory => _logService?.LogRootDirectory ?? "--";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    #endregion

    #region 命令

    public ICommand RefreshCommand { get; }

    public ICommand OpenLogFolderCommand { get; }

    public ICommand SaveSettingsCommand { get; }

    #endregion

    #region 方法

    /// <summary>具备日志查看权限时才允许刷新记录或打开日志目录。</summary>
    private bool CanExecuteViewLogs(object? parameter) => CanViewLogs;

    /// <summary>同时具备日志查看与存储设置权限时才允许保存配置。</summary>
    private bool CanExecuteSaveSettings(object? parameter) => CanEditSettings;

    /// <summary>刷新日志及设置权限的绑定与命令状态，失去查看权限时清空已显示日志。</summary>
    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(CanViewLogs));
        OnPropertyChanged(nameof(CanEditSettings));
        foreach (var command in new[] { RefreshCommand, OpenLogFolderCommand, SaveSettingsCommand })
            (command as RelayCommand)?.RaiseCanExecuteChanged();
        if (!CanViewLogs) Logs.Clear();
    }


    /// <summary>解除语言变化订阅，避免已退出页面继续加载日志。</summary>
    public void Dispose()
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    /// <summary>重新加载日志存储配置，再按当前日期和类别刷新记录。</summary>
    public void ReloadSettings() { LoadSettings(); Refresh(); }

    /// <summary>从配置和日志服务加载当前存储选项，并更新实际日志目录的显示。</summary>
    private void LoadSettings()
    {
        if (_appConfigService is not null)
        {
            LogDirectory = _logService?.LogRootDirectory
                ?? ResolveLogDirectory(_appConfigService.Current.LogDirectory);
            LogRetentionDays = _appConfigService.Current.LogRetentionDays;
            LogMaxSizeMb = _appConfigService.Current.LogMaxSizeMb;
        }

        OnPropertyChanged(nameof(ResolvedLogDirectory));
    }

    /// <summary>将日志目录解析为绝对路径，相对路径以程序目录为基准。</summary>
    private static string ResolveLogDirectory(string logDirectory)
    {
        return Path.GetFullPath(Path.IsPathRooted(logDirectory)
            ? logDirectory
            : Path.Combine(AppContext.BaseDirectory, logDirectory));
    }
    /// <summary>校验权限后应用并持久化日志存储选项，持久化失败时恢复原运行选项。</summary>
    private void SaveSettings(object? parameter)
    {
        if (!CanEditSettings) { StatusMessage = LanguageManager.GetString("Permission_Denied"); return; }
        if (_appConfigService is null || _logService is null)
        {
            StatusMessage = LanguageManager.GetString("Log_ServiceUnavailable");
            return;
        }

        try
        {
            var previousOptions = _logService.Options;
            var newOptions = new LogStorageOptions(_logService.LogRootDirectory, LogRetentionDays, LogMaxSizeMb);
            _logService.ApplyOptions(newOptions);

            try
            {
                _appConfigService.SetLogSettings(
                    newOptions.LogDirectory,
                    newOptions.RetentionDays,
                    newOptions.MaxSizeMb);
            }
            catch
            {
                // 配置未能持久化时恢复运行中的日志选项，保持与磁盘配置一致。
                _logService.ApplyOptions(previousOptions);
                throw;
            }

            LoadSettings();
            _logService.Operation("修改日志存储配置", "LogManagement", new
            {
                _appConfigService.Current.LogDirectory,
                _appConfigService.Current.LogRetentionDays,
                _appConfigService.Current.LogMaxSizeMb
            });

            StatusMessage = LanguageManager.GetString("Log_SettingsSaved");
        }
        catch (Exception exception)
        {
            _logService.Alarm("应用日志存储配置失败", "LogManagement", exception: exception);
            StatusMessage = LanguageManager.GetString("Log_SettingsError");
        }
    }

    /// <summary>清空旧记录后按所选日期和类别查询日志，并显示本次加载结果。</summary>
    private void Refresh(object? parameter = null)
    {
        Logs.Clear();
        if (!CanViewLogs) return;

        if (_logService is null)
        {
            StatusMessage = LanguageManager.GetString("Log_ServiceUnavailable");
            return;
        }

        foreach (var entry in _logService.Query(SelectedDate, SelectedCategory.Category))
        {
            Logs.Add(entry);
        }

        StatusMessage = string.Format(
            LanguageManager.GetString("Log_StatusLoaded"),
            SelectedDate.ToString("yyyy-MM-dd"),
            SelectedCategory.DisplayName,
            Logs.Count);
    }

    /// <summary>在具备查看权限时创建并打开所选日期对应的日志目录。</summary>
    private void OpenLogFolder(object? parameter)
    {
        if (!CanViewLogs) return;
        if (_logService is null)
        {
            StatusMessage = LanguageManager.GetString("Log_ServiceUnavailable");
            return;
        }

        var directory = Path.Combine(
            _logService.LogRootDirectory,
            SelectedDate.ToString("yyyyMMdd"));

        Directory.CreateDirectory(directory);
        Process.Start(new ProcessStartInfo
        {
            FileName = directory,
            UseShellExecute = true
        });
    }

    /// <summary>更新日志类别的本地化名称，并重新加载当前查询结果和状态提示。</summary>
    private void OnLanguageChanged(object? sender, EventArgs eventArgs)
    {
        foreach (var category in Categories)
        {
            category.RefreshLocalization();
        }

        OnPropertyChanged(nameof(SelectedCategory));
        Refresh();
    }

    #endregion
}
