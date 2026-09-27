using Common.Logging;
using Common.Mvvm;
using Language.Services;

namespace Pages.ViewModels;

public sealed class LogCategoryOption : ObservableObject
{
    public LogCategoryOption(LogCategory category)
    {
        Category = category;
    }

    public LogCategory Category { get; }

    public string DisplayName => LanguageManager.GetString(Category switch
    {
        LogCategory.Operation => "Log_Category_Operation",
        LogCategory.Alarm => "Log_Category_Alarm",
        LogCategory.Debug => "Log_Category_Debug",
        LogCategory.Communication => "Log_Category_Communication",
        _ => "Log_Category_Process"
    });

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(DisplayName));
    }
}