using Common.Mvvm;
using Common.Models;
using Language.Services;

namespace Main.ViewModels;

public sealed class SubMenuItemViewModel : ObservableObject
{
    public SubMenuItemViewModel(string titleKey, string descriptionKey, string pageKey)
    {
        Configuration = new AppMenuItem { Title = titleKey, Name = pageKey, Remark = descriptionKey };
        TitleKey = titleKey;
        DescriptionKey = descriptionKey;
        PageKey = pageKey;
    }

    public SubMenuItemViewModel(AppMenuItem menu) : this(menu.Title, menu.Remark, menu.Name)
    {
        Configuration = menu;
    }

    #region 属性

    public AppMenuItem Configuration { get; }

    public string TitleKey { get; }

    public string DescriptionKey { get; }

    public string PageKey { get; }

    public string Title => LanguageManager.GetString(TitleKey);

    public string Description => LanguageManager.GetString(DescriptionKey);

    #endregion

    #region 命令

    #endregion

    #region 方法

    /// <summary>通知子菜单标题和说明按当前语言重新显示。</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
    }

    #endregion
}
