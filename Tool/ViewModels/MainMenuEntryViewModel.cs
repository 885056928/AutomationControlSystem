using System.Collections.ObjectModel;
using Common.Models;
using Common.Mvvm;
using Language.Services;

namespace Tool.ViewModels;

/// <summary>Main 菜单的编辑草稿；编辑期间不直接修改配置文件。</summary>
public sealed class MainMenuEntryViewModel : ObservableObject
{
    public MainMenuEntryViewModel(AppMenuItem item)
    {
        _title = item.Title;_name = item.Name;_isVisible = item.IsVisible;_remark = item.Remark;_iconData = item.IconData;
        foreach (var child in item.Children) Children.Add(new MainMenuEntryViewModel(child));
    }

    #region 属性
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected,value); }
    private string _title;
    private string _name;
    private bool _isVisible;
    private string _remark;
    private string _iconData;
    public string Title { get => _title; set { if (SetProperty(ref _title, value)) OnPropertyChanged(nameof(DisplayTitle)); } }
    public string DisplayTitle => LanguageManager.GetString(Title);
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public bool IsVisible { get => _isVisible; set => SetProperty(ref _isVisible, value); }
    public string Remark { get => _remark; set => SetProperty(ref _remark, value); }
    public string IconData { get => _iconData; set => SetProperty(ref _iconData, value); }
    public ObservableCollection<MainMenuEntryViewModel> Children { get; } = [];
    #endregion
    #region 命令
    #endregion
    #region 方法
    /// <summary>递归将菜单及子项草稿转换为独立配置对象，供校验和保存使用。</summary>
    public AppMenuItem ToConfig() => new()
    {
        Title = Title, Name = Name, IsVisible = IsVisible, Remark = Remark, IconData = IconData,
        Children = Children.Select(child => child.ToConfig()).ToList()
    };
    #endregion
}
