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

    private bool CanExecuteViewLogs(object? parameter) => CanViewLogs;

    private bool CanExecuteSaveSettings(object? parameter) => CanEditSettings;

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(CanViewLogs));
        OnPropertyChanged(nameof(CanEditSettings));
        foreach (var command in new[] { RefreshCommand, OpenLogFolderCommand, SaveSettingsCommand })
            (command as RelayCommand)?.RaiseCanExecuteChanged();
        if (!CanViewLogs) Logs.Clear();
    }


    public void Dispose()
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    public void ReloadSettings() { LoadSettings(); Refresh(); }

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

    private static string ResolveLogDirectory(string logDirectory)
    {
        return Path.GetFullPath(Path.IsPathRooted(logDirectory)
            ? logDirectory
            : Path.Combine(AppContext.BaseDirectory, logDirectory));
    }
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
