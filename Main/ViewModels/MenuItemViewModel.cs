using Common.Mvvm;
using Common.Models;
using Language.Services;

namespace Main.ViewModels;

public sealed class MenuItemViewModel : ObservableObject
{
    public MenuItemViewModel(
        string titleKey,
        string descriptionKey,
        string iconData,
        IReadOnlyList<SubMenuItemViewModel> subMenuItems)
    {
        Configuration = new AppMenuItem { Title = titleKey, Name = titleKey, Remark = descriptionKey, IconData = iconData };
        TitleKey = titleKey;
        DescriptionKey = descriptionKey;
        IconData = iconData;
        SubMenuItems = subMenuItems;
    }

    public MenuItemViewModel(AppMenuItem menu, IReadOnlyList<SubMenuItemViewModel> subMenuItems)
        : this(menu.Title, menu.Remark, menu.IconData, subMenuItems)
    {
        Configuration = menu;
    }

    #region 属性

    public AppMenuItem Configuration { get; }
    public string Name => Configuration.Name;

    public string TitleKey { get; }

    public string DescriptionKey { get; }

    public string IconData { get; }

    public IReadOnlyList<SubMenuItemViewModel> SubMenuItems { get; }

    public string Title => LanguageManager.GetString(TitleKey);

    public string Description => LanguageManager.GetString(DescriptionKey);
    public string Remark => Description;

    #endregion

    #region 命令

    #endregion

    #region 方法

    /// <summary>刷新一级菜单标题和说明，并通知所有子菜单更新本地化显示。</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Remark));

        foreach (var subMenuItem in SubMenuItems)
        {
            subMenuItem.RefreshLocalization();
        }
    }

    #endregion
}
