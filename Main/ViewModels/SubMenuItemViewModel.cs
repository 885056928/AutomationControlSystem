using Common.Mvvm;
using Language.Services;

namespace Main.ViewModels;

public sealed class SubMenuItemViewModel : ObservableObject
{
    #region 属性

    public string TitleKey { get; }

    public string DescriptionKey { get; }

    public string PageKey { get; }

    public string Title => LanguageManager.GetString(TitleKey);

    public string Description => LanguageManager.GetString(DescriptionKey);

    #endregion

    #region 命令

    #endregion

    #region 方法

    public SubMenuItemViewModel(string titleKey, string descriptionKey, string pageKey)
    {
        TitleKey = titleKey;
        DescriptionKey = descriptionKey;
        PageKey = pageKey;
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
    }

    #endregion
}
