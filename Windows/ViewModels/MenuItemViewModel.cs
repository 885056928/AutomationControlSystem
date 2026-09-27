using Common.Mvvm;
using Language.Services;

namespace Windows.ViewModels;

public sealed class MenuItemViewModel : ObservableObject
{
    public MenuItemViewModel(
        string titleKey,
        string descriptionKey,
        string iconData,
        IReadOnlyList<SubMenuItemViewModel> subMenuItems)
    {
        TitleKey = titleKey;
        DescriptionKey = descriptionKey;
        IconData = iconData;
        SubMenuItems = subMenuItems;
    }

    public string TitleKey { get; }

    public string DescriptionKey { get; }

    public string IconData { get; }

    public IReadOnlyList<SubMenuItemViewModel> SubMenuItems { get; }

    public string Title => LanguageManager.GetString(TitleKey);

    public string Description => LanguageManager.GetString(DescriptionKey);

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));

        foreach (var subMenuItem in SubMenuItems)
        {
            subMenuItem.RefreshLocalization();
        }
    }
}
