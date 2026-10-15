namespace Common.Models;

/// <summary>程序菜单配置；名称用于页面路由，标题和备注用于显示。</summary>
public sealed class AppMenuItem
{
    public string Title { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsVisible { get; set; } = true;
    public string Remark { get; set; } = string.Empty;
    public string IconData { get; set; } = string.Empty;
    public List<AppMenuItem> Children { get; set; } = [];
}
