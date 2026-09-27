using Common.Mvvm;
using Language.Services;

namespace Windows.ViewModels;

public sealed class SubMenuItemViewModel : ObservableObject
{
    public SubMenuItemViewModel(string titleKey, string descriptionKey, string pageKey)
    {
        TitleKey = titleKey;
        DescriptionKey = descriptionKey;
        PageKey = pageKey;
    }

    public string TitleKey { get; }

    public string DescriptionKey { get; }

    public string PageKey { get; }

    public string Title => LanguageManager.GetString(TitleKey);

    public string Description => LanguageManager.GetString(DescriptionKey);

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
    }
}
