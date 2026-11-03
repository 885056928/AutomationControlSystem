using System.IO;
using Common.Models;
using Common.Persistence;

namespace Common.Services;

/// <summary>统一菜单 JSON 读写；菜单仅决定展示，不能替代实际用户权限。</summary>
public sealed class AppMenuConfigService
{
    private readonly JsonFileStore<AppMenuConfig> _store;
    private readonly Func<AppMenuConfig> _defaultFactory;
    private readonly HashSet<string> _pageNames;
    private readonly int _maxDepth;

    public AppMenuConfigService(string? configPath = null, Func<AppMenuConfig>? defaultFactory = null)
    {
        _store = new JsonFileStore<AppMenuConfig>(configPath ??
            Path.Combine(AppContext.BaseDirectory, "Config", "App", "AppMenuConfig.json"));
        _defaultFactory = defaultFactory ?? AppMenuDefaults.CreateTool;
        var defaults = _defaultFactory();
        _maxDepth = defaults.Menus.Any(menu => menu.Children.Count > 0) ? 2 : 1;
        _pageNames = defaults.Menus.SelectMany(menu => menu.Children.Count > 0 ? menu.Children : [menu])
            .Select(menu => menu.Name).ToHashSet(StringComparer.Ordinal);
    }

    public string ConfigPath => _store.FilePath;

    public AppMenuConfig Load()
    {
        var config = _store.Load(_defaultFactory);
        Validate(config);
        // 升级仅补齐已存在的运动控制分组，不覆盖用户标题、隐藏状态或其他菜单配置。
        var motion = config.Menus.FirstOrDefault(menu => menu.Name == "MotionControl");
        if (_pageNames.Contains("ModuleTest") && motion is { Children.Count: > 0 } &&
            !config.Menus.SelectMany(menu => menu.Children).Any(menu => menu.Name == "ModuleTest"))
        {
            motion.Children.Add(new AppMenuItem { Title = "Sub_Motion_ModuleTest", Name = "ModuleTest", Remark = "Sub_Motion_ModuleTestDescription" });
            Save(config);
        }
        return config;
    }

    public void Save(AppMenuConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        Validate(config);
        _store.Save(config);
    }

    /// <summary>校验已读取或待保存的菜单文档，不读写文件。</summary>
    public void Validate(AppMenuConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (config.Menus is null) throw new InvalidDataException("菜单配置 menus 不能为 null。");
        var names = new HashSet<string>(StringComparer.Ordinal);
        ValidateItems(config.Menus, names, 1);
    }

    private void ValidateItems(List<AppMenuItem> menus, HashSet<string> names, int depth)
    {
        if (depth > _maxDepth) throw new InvalidDataException("菜单层级与当前程序不匹配。");
        foreach (var menu in menus)
        {
            if (menu is null || string.IsNullOrWhiteSpace(menu.Title) || string.IsNullOrWhiteSpace(menu.Name))
                throw new InvalidDataException("菜单标题和名称不能为空。");
            if (!names.Add(menu.Name)) throw new InvalidDataException($"菜单名称重复：{menu.Name}。");
            if (menu.Children is null) throw new InvalidDataException($"菜单 {menu.Name} 的 children 不能为 null。");
            if (menu.Children.Count > 0) ValidateItems(menu.Children, names, depth + 1);
            // 分组可暂时没有子菜单；实际页面所在层级仍严格校验路由。
            else if (depth == _maxDepth && !_pageNames.Contains(menu.Name))
                throw new InvalidDataException($"不支持的页面名称：{menu.Name}。");
        }
    }
}
