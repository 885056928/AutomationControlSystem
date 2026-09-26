using Language.Services;

namespace Main.ViewModels;

public sealed class MenuItemViewModel : ObservableObject
{
    public MenuItemViewModel(string titleKey, string descriptionKey, string iconData)
    {
        TitleKey = titleKey;
        DescriptionKey = descriptionKey;
        IconData = iconData;
    }

    public string TitleKey { get; }

    public string DescriptionKey { get; }

    public string IconData { get; }

    public string Title => LanguageManager.GetString(TitleKey);

    public string Description => LanguageManager.GetString(DescriptionKey);

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
    }
}
