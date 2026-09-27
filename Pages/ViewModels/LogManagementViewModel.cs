using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using Common.Logging;
using Common.Mvvm;
using Language.Services;

namespace Pages.ViewModels;

public sealed class LogManagementViewModel : ObservableObject, IDisposable
{
    private readonly ILogService? _logService;
    private LogCategoryOption _selectedCategory;
    private DateTime _selectedDate = DateTime.Today;
    private string _statusMessage = string.Empty;

    public LogManagementViewModel(ILogService? logService)
    {
        _logService = logService;
        Categories =
        [
            new LogCategoryOption(LogCategory.Operation),
            new LogCategoryOption(LogCategory.Alarm),
            new LogCategoryOption(LogCategory.Debug),
            new LogCategoryOption(LogCategory.Communication),
            new LogCategoryOption(LogCategory.Process)
        ];

        _selectedCategory = Categories[0];
        RefreshCommand = new RelayCommand(_ => Refresh());
        OpenLogFolderCommand = new RelayCommand(_ => OpenLogFolder());
        LanguageManager.LanguageChanged += OnLanguageChanged;
        Refresh();
    }

    public ObservableCollection<LogEntry> Logs { get; } = [];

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

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public ICommand RefreshCommand { get; }

    public ICommand OpenLogFolderCommand { get; }

    public void Dispose()
    {
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }

    private void Refresh()
    {
        Logs.Clear();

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

    private void OpenLogFolder()
    {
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
}