using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Common.Models;
using Common.Persistence;
using Common.Mvvm;
using Common.Services;
using Microsoft.Win32;

namespace Tool.ViewModels;

/// <summary>按读取文件匹配 Main 或 Tool 的菜单，复用公共配置校验与原子保存。</summary>
public sealed class MainMenuConfigViewModel : ObservableObject
{
    public MainMenuConfigViewModel(string? configPath = null, string? toolConfigPath = null)
    {
        _configPath = configPath ?? FindMainConfig();
        _toolConfigPath = Path.GetFullPath(toolConfigPath ?? Path.Combine(AppContext.BaseDirectory,"Config","App","AppMenuConfig.json"));
        BrowseCommand = new RelayCommand(
            ExecuteBrowse,
            CanBrowse);
        LoadCommand = new RelayCommand(
            ExecuteLoad,
            CanLoad);
        AddPrimaryCommand = new RelayCommand(
            ExecuteAddPrimary,
            CanAddPrimary);
        AddSecondaryCommand = new RelayCommand(
            ExecuteAddSecondary,
            CanAddSecondary);
        MoveCommand = new RelayCommand(
            ExecuteMove,
            CanMove);
        SaveCommand = new RelayCommand(
            ExecuteSave,
            CanSave);
        CancelCommand = new RelayCommand(
            ExecuteCancel,
            CanCancel);

        _commands.AddRange([
            (RelayCommand)BrowseCommand,
            (RelayCommand)LoadCommand,
            (RelayCommand)AddPrimaryCommand,
            (RelayCommand)AddSecondaryCommand,
            (RelayCommand)MoveCommand,
            (RelayCommand)SaveCommand,
            (RelayCommand)CancelCommand,
        ]);
    }

    #region 属性
    private readonly string _toolConfigPath;
    private readonly List<RelayCommand> _commands = [];
    private AppMenuConfigService? _service;
    private AppMenuConfig? _savedConfig;
    private bool _isToolConfig;
    private string _configPath;
    private string _statusMessage = "请选择 Main.exe、Tool.exe 或对应的 AppMenuConfig.json。";
    private MainMenuEntryViewModel? _selectedMenu;
    private AppMenuItem? _selectedPage;
    private MainMenuEntryViewModel? _targetGroup;
    public string ConfigPath { get => _configPath; set { if(SetProperty(ref _configPath,value)) RefreshCommands(); } }
    public bool IsToolConfig => _isToolConfig;
    public bool IsMainConfig => !_isToolConfig;
    public string ProgramName => IsLoaded ? IsToolConfig ? "Tool" : "Main" : "程序";
    public string PageTitle => ProgramName + " 菜单配置";
    public string StructureDescription => !IsLoaded ? "选择菜单配置文件，按内容匹配 Main 或 Tool。" : IsToolConfig ? "管理 Tool 的单级菜单；保存后重启 Tool 生效。" : "管理 Main 一级分组和二级页面；保存后重启 Main 生效。";
    public string NameDescription => IsToolConfig ? "名称（Tool 页面路由）" : "名称（一级为分组标识，二级为页面路由）";
    public string AddPrimaryLabel => IsToolConfig ? "新增菜单" : "新增一级菜单";
    public string LoadedPath => _service?.ConfigPath ?? "尚未加载 Main 菜单";
    public ObservableCollection<MainMenuEntryViewModel> Menus { get; } = [];
    public ObservableCollection<AppMenuItem> AvailablePages { get; } = [];
    public MainMenuEntryViewModel? SelectedMenu
    {
        get => _selectedMenu;
        set { if(value is not null && !Menus.Contains(value) && ParentOf(value) is null) return; if (SetProperty(ref _selectedMenu, value)) { TargetGroup = ParentOf(value);OnPropertyChanged(nameof(IsSecondary));OnPropertyChanged(nameof(HasSelectedMenu));if(value is not null) value.IsSelected=true;RefreshCommands(); } }
    }
    public AppMenuItem? SelectedPage { get => _selectedPage; set { if (SetProperty(ref _selectedPage, value)) RefreshCommands(); } }
    public MainMenuEntryViewModel? TargetGroup { get => _targetGroup; set { if (SetProperty(ref _targetGroup, value)) RefreshCommands(); } }
    public bool HasSelectedMenu => SelectedMenu is not null;
    public bool IsSecondary => ParentOf(SelectedMenu) is not null;
    public bool IsLoaded => _service is not null;
    public string StatusMessage { get => _statusMessage; private set => SetProperty(ref _statusMessage, value); }
    #endregion
    #region 命令
    public ICommand BrowseCommand { get; }
    public ICommand LoadCommand { get; }
    public ICommand AddPrimaryCommand { get; }
    public ICommand AddSecondaryCommand { get; }
    public ICommand MoveCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    #endregion
    #region 方法
    /// <summary>首次切入页面时读取现有文件；不在 Tool 启动时生成 Main 配置。</summary>
    public void LoadExisting()
    {
        if (!IsLoaded && File.Exists(ConfigPath)) Run(Load);
    }
    // RelayCommand.Execute 不会自动检查可用条件，直接调用命令时也要保持原有的状态限制。
    /// <summary>打开程序或菜单配置选择入口，并统一报告加载错误。</summary>
    private void ExecuteBrowse(object? parameter)
    {
        if (!CanBrowse(parameter)) return;
        Run(Browse);
    }

    /// <summary>菜单维护页面始终允许选择其他程序或配置文件。</summary>
    private bool CanBrowse(object? parameter) => true;

    /// <summary>确认路径及页面状态允许后加载配置。</summary>
    private void ExecuteLoad(object? parameter)
    {
        if (!CanLoad(parameter)) return;
        Run(Load);
    }

    /// <summary>判断是否已填写待加载的菜单配置路径。</summary>
    private bool CanLoad(object? parameter) => !string.IsNullOrWhiteSpace(ConfigPath);

    /// <summary>按已加载程序的菜单结构新增一级分组或 Tool 页面草稿。</summary>
    private void ExecuteAddPrimary(object? parameter)
    {
        if (!CanAddPrimary(parameter)) return;
        Run(AddPrimary);
    }

    /// <summary>判断已加载菜单；Tool 还需选中一个尚未使用的页面。</summary>
    private bool CanAddPrimary(object? parameter) => IsLoaded && (!IsToolConfig || SelectedPage is not null);

    /// <summary>确认已加载 Main 配置并选好菜单和页面后新增二级草稿。</summary>
    private void ExecuteAddSecondary(object? parameter)
    {
        if (!CanAddSecondary(parameter)) return;
        Run(AddSecondary);
    }

    /// <summary>判断当前是已加载的 Main 配置，且已选择菜单和可用页面。</summary>
    private bool CanAddSecondary(object? parameter) => IsLoaded && IsMainConfig && SelectedMenu is not null && SelectedPage is not null;

    /// <summary>确认目标分组有效后移动当前二级菜单草稿。</summary>
    private void ExecuteMove(object? parameter)
    {
        if (!CanMove(parameter)) return;
        Run(Move);
    }

    /// <summary>判断所选菜单为二级项，且目标是与原父级不同的现有一级分组。</summary>
    private bool CanMove(object? parameter) => IsSecondary && TargetGroup is not null && Menus.Contains(TargetGroup) && !ReferenceEquals(TargetGroup,ParentOf(SelectedMenu));

    /// <summary>确认已加载菜单后校验并保存当前草稿，统一报告操作错误。</summary>
    private void ExecuteSave(object? parameter)
    {
        if (!CanSave(parameter)) return;
        Run(Save);
    }

    /// <summary>判断当前已加载菜单服务，允许校验并保存草稿。</summary>
    private bool CanSave(object? parameter) => IsLoaded;

    /// <summary>已加载配置时丢弃菜单草稿，恢复上次加载或保存的菜单。</summary>
    private void ExecuteCancel(object? parameter)
    {
        if (!CanCancel(parameter)) return;
        Run(Cancel);
    }

    /// <summary>判断当前是否有已加载的菜单可供恢复。</summary>
    private bool CanCancel(object? parameter) => IsLoaded;

    /// <summary>执行菜单维护操作，显示文件或配置错误，并在结束时更新命令可用性。</summary>
    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or FormatException or NotSupportedException)
        {
            StatusMessage = "操作失败：" + exception.Message;
        }
        finally
        {
            RefreshCommands();
        }
    }

    /// <summary>选择程序或配置文件，将程序路径映射到对应菜单配置后加载。</summary>
    private void Browse()
    {
        var dialog = new OpenFileDialog { Filter="程序或菜单配置|Main.exe;Tool.exe;AppMenuConfig.json|所有文件|*.*",CheckFileExists=true };
        if (dialog.ShowDialog() != true) return;
        ConfigPath = Path.GetExtension(dialog.FileName).Equals(".exe",StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Path.GetDirectoryName(dialog.FileName)!,"Config","App","AppMenuConfig.json") : dialog.FileName;
        Load();
    }
    /// <summary>读取并校验菜单内容，识别 Main 或 Tool 结构后建立可编辑草稿。</summary>
    private void Load()
    {
        var fullPath = Path.GetFullPath(ConfigPath);
        // 同名配置不能靠文件名区分；先读取内容，再匹配当前程序的路由与层级。
        var store = new JsonFileStore<AppMenuConfig>(fullPath);
        var config = store.Load(() => throw new FileNotFoundException("菜单配置文件不存在，请选择已有文件。", fullPath));
        if(config.Menus is null || config.Menus.Any(menu => menu is null || menu.Children is null))
            throw new InvalidDataException("菜单结构无效。");
        var toolNames = AppMenuDefaults.CreateTool().Menus.Select(menu => menu.Name).ToHashSet(StringComparer.Ordinal);
        var hasToolRoute = config.Menus.Any(menu => toolNames.Contains(menu.Name));
        var tool = config.Menus.Count == 0 ? fullPath.Equals(_toolConfigPath,StringComparison.OrdinalIgnoreCase)
            : config.Menus.All(menu => menu.Children.Count == 0 && toolNames.Contains(menu.Name));
        // Main 允许自定义分组名，不能仅因某个分组与 Tool 路由同名就拒绝整个 Main 文档。
        var mainGroups = AppMenuDefaults.CreateMain().Menus.Select(menu => menu.Name).ToHashSet(StringComparer.Ordinal);
        var hasMainStructure = config.Menus.Any(menu => menu.Children.Count > 0 || mainGroups.Contains(menu.Name));
        if(hasToolRoute && !tool && !hasMainStructure) throw new InvalidDataException("配置混用了 Main 与 Tool 菜单，请检查文件。");
        var candidate = new AppMenuConfigService(fullPath,tool ? AppMenuDefaults.CreateTool : AppMenuDefaults.CreateMain);
        // 单次读取所得配置先校验，不用重新读文件，以免两次读取期间内容变化导致错误匹配。
        candidate.Validate(config);
        _isToolConfig = tool;_service = candidate;_savedConfig = config;RestoreDraft();ConfigPath = fullPath;
        foreach(var property in new[] { nameof(LoadedPath),nameof(IsLoaded),nameof(IsToolConfig),nameof(IsMainConfig),nameof(ProgramName),nameof(PageTitle),nameof(StructureDescription),nameof(AddPrimaryLabel),nameof(NameDescription) }) OnPropertyChanged(property);
        StatusMessage = $"已加载 {ProgramName} 菜单；保存后重启 {ProgramName} 生效。";
    }
    /// <summary>从上次加载或保存的配置重建菜单草稿，并恢复选择及可用页面列表。</summary>
    private void RestoreDraft()
    {
        SelectedMenu = null;Menus.Clear();
        foreach (var menu in _savedConfig!.Menus) Menus.Add(new MainMenuEntryViewModel(menu));
        SelectedMenu = Menus.FirstOrDefault();RefreshAvailablePages();
    }
    /// <summary>为 Main 新增唯一分组，或将尚未使用的 Tool 页面加入菜单草稿。</summary>
    private void AddPrimary()
    {
        if(IsToolConfig)
        {
            var requested=SelectedPage!.Name;RefreshAvailablePages();
            var page=AvailablePages.FirstOrDefault(page => page.Name==requested) ?? throw new InvalidDataException("该 Tool 页面已经使用。");
            var entry=new MainMenuEntryViewModel(page);Menus.Add(entry);SelectedMenu=entry;RefreshAvailablePages();
            StatusMessage="已新增 Tool 菜单草稿，点击保存写入当前配置。";return;
        }
        var names = Menus.SelectMany(menu => new[] { menu }.Concat(menu.Children)).Select(menu => menu.Name).ToHashSet();
        var name = "NewMenu";for(var index=1;names.Contains(name);index++) name="NewMenu"+index;
        var menu = new MainMenuEntryViewModel(new AppMenuItem { Title="新一级菜单",Name=name });
        Menus.Add(menu);SelectedMenu=menu;StatusMessage="已新增一级菜单草稿；添加或移动二级菜单后，Main 才会显示该分组。";
    }
    /// <summary>将尚未使用的 Main 页面加入当前分组，仅修改菜单草稿。</summary>
    private void AddSecondary()
    {
        // 二级名称是 Main 的页面路由，不能创建不存在的业务页面或重复路由。
        var requestedName = SelectedPage!.Name;
        RefreshAvailablePages();
        var page = AvailablePages.FirstOrDefault(item => item.Name==requestedName) ?? throw new InvalidDataException("没有未使用的 Main 页面；可将已有二级菜单移动到新的一级菜单。");
        var group = ParentOf(SelectedMenu) ?? SelectedMenu!;
        var child = new MainMenuEntryViewModel(page);group.Children.Add(child);SelectedMenu=child;
        RefreshAvailablePages();StatusMessage="已新增二级菜单草稿，点击保存写入 Main 配置。";
    }
    /// <summary>将当前二级菜单移入目标一级分组，保留移动项的选中状态。</summary>
    private void Move()
    {
        var parent=ParentOf(SelectedMenu)!;var selected=SelectedMenu!;var target=TargetGroup!;
        parent.Children.Remove(selected);target.Children.Add(selected);SelectedMenu=null;SelectedMenu=selected;
        StatusMessage="已调整二级菜单所属分组，点击保存写入 Main 配置。";
    }
    /// <summary>查找菜单草稿所属的一级分组；一级项或空项返回空值。</summary>
    private MainMenuEntryViewModel? ParentOf(MainMenuEntryViewModel? item) => item is null ? null : Menus.FirstOrDefault(menu => menu.Children.Contains(item));
    /// <summary>排除草稿中已使用的页面路由，并尽量保留原可用页面选择。</summary>
    private void RefreshAvailablePages()
    {
        var previous=SelectedPage?.Name;var used=Menus.SelectMany(menu => new[] { menu }.Concat(menu.Children)).Select(menu => menu.Name).ToHashSet();
        AvailablePages.Clear();
        foreach(var page in (IsToolConfig ? AppMenuDefaults.CreateTool().Menus : AppMenuDefaults.CreateMain().Menus.SelectMany(menu => menu.Children)).Where(page => !used.Contains(page.Name))) AvailablePages.Add(page);
        SelectedPage=AvailablePages.FirstOrDefault(page => page.Name==previous) ?? AvailablePages.FirstOrDefault();
    }
    /// <summary>校验草稿中的图标几何数据并保存到已加载文件，更新已保存快照。</summary>
    private void Save()
    {
        var draft=new AppMenuConfig { Menus=Menus.Select(menu => menu.ToConfig()).ToList() };
        // 图标字符串将由 Main 转换为几何图形，保存前校验以避免写入无法显示的图标。
        foreach(var menu in draft.Menus.SelectMany(menu => new[] { menu }.Concat(menu.Children)))
            if(!string.IsNullOrWhiteSpace(menu.IconData)) System.Windows.Media.Geometry.Parse(menu.IconData);
        // 保存始终写入已加载的文件，文本框尚未加载的新路径不能重定向写入。
        _service!.Save(draft);_savedConfig=draft;RefreshAvailablePages();StatusMessage=$"{ProgramName} 菜单已保存，重启 {ProgramName} 生效。";
    }
    /// <summary>用上次加载或保存的快照恢复菜单草稿，丢弃尚未保存的调整。</summary>
    private void Cancel() { RestoreDraft();StatusMessage="已取消修改，恢复上次加载或保存的菜单。"; }
    /// <summary>通知所有维护命令重新计算可执行状态。</summary>
    private void RefreshCommands() { foreach(var command in _commands) command.RaiseCanExecuteChanged(); }
    /// <summary>在开发输出目录结构中推导 Main 菜单路径，其他部署位置留待用户选择。</summary>
    private static string FindMainConfig()
    {
        var program = new DirectoryInfo(AppContext.BaseDirectory);
        // 开发环境的两套输出目录并列；部署后由用户明确选择 Main 程序或配置。
        if(program.Parent?.Parent?.Parent?.Name=="Tool" && program.Parent.Parent.Parent.Parent is { } solution)
            return Path.Combine(solution.FullName,"Main","bin",program.Parent.Name,program.Name,"Config","App","AppMenuConfig.json");
        return string.Empty;
    }
    #endregion
}
