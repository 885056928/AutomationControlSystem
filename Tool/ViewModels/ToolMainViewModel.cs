using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Windows.Threading;
using BasicConfig.Services;
using BasicConfig.ViewModels;
using Common.Models;
using Common.Mvvm;
using Common.Services;
using Tool.Services;

namespace Tool.ViewModels;

public sealed class ToolMainViewModel : ObservableObject, IDisposable
{
    public ToolMainViewModel(AppMenuConfigService? menuConfigService = null)
    {
        var service = menuConfigService ?? new AppMenuConfigService();
        var config = service.Load();
        MainMenuConfig = new MainMenuConfigViewModel(toolConfigPath:service.ConfigPath);
        MenuItems = config.Menus.Where(menu => menu.IsVisible).ToList();
        SelectedMenu = MenuItems.FirstOrDefault();
        SpeedConfig.PropertyChanged += OnDatabaseChanged;
        AxisConfig.PropertyChanged += OnDatabaseChanged;
        IoConfig.PropertyChanged += OnDatabaseChanged;
        SolenoidValveConfig.PropertyChanged += OnDatabaseChanged;
        TeachPointConfig.PropertyChanged += OnTeachConfigChanged;
        Database.PropertyChanged += OnDatabaseChanged;
        MainMenuConfig.PropertyChanged += OnDatabaseChanged;
        // 状态栏时钟在 UI 线程通知，退出时解除订阅。
        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += OnClockTick;_clockTimer.Start();
    }

    #region 属性
    private readonly DispatcherTimer _clockTimer;
    private AppMenuItem? _selectedMenu;
    public IReadOnlyList<AppMenuItem> MenuItems { get; }
    public SpeedConfigViewModel SpeedConfig { get; } = new();
    public AxisConfigViewModel AxisConfig { get; } = new();
    public IoConfigViewModel IoConfig { get; } = new();
    public SolenoidValveConfigViewModel SolenoidValveConfig { get; } = new();
    public TeachPointConfigViewModel TeachPointConfig { get; } = new(canEditPoints: true,
        configPath: Path.Combine(ToolConfigPaths.MachineDirectory, TeachPointConfigService.FileName));
    public DatabaseViewModel Database { get; } = new();
    public MainMenuConfigViewModel MainMenuConfig { get; }
    public AppMenuItem? SelectedMenu
    {
        get => _selectedMenu;
        set
        {
            if (value is not null && !MenuItems.Contains(value)) return;
            if (SetProperty(ref _selectedMenu, value))
            {
                if (value?.Name == "SpeedConfig") SpeedConfig.LoadExisting();
                if (value?.Name == "AxisConfig") AxisConfig.LoadExisting();
                if(value?.Name=="IoConfig") IoConfig.LoadExisting();
                if (value?.Name == "SolenoidValveConfig") SolenoidValveConfig.LoadExisting();
                if (value?.Name == "TeachPointConfig") TeachPointConfig.LoadOnEntry();
                if(value?.Name=="MainMenuConfig") MainMenuConfig.LoadExisting();
                OnPropertyChanged(nameof(SelectedPageName));OnPropertyChanged(nameof(StatusMessage));
            }
        }
    }
    public string? SelectedPageName => SelectedMenu?.Name;
    public string StatusMessage => SelectedPageName switch
    {
        "SpeedConfig" => SpeedConfig.StatusMessage,
        "AxisConfig" => AxisConfig.StatusMessage,
        "IoConfig" => IoConfig.StatusMessage,
        "SolenoidValveConfig" => SolenoidValveConfig.StatusMessage,
        "TeachPointConfig" => TeachPointConfig.Status,
        "MainMenuConfig" => MainMenuConfig.StatusMessage,
        _ => Database.StatusMessage
    };
    public string CurrentTime => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    public string ToolVersion => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
    #endregion
    #region 命令
    #endregion
    #region 方法
    /// <summary>子页面状态消息变化时通知主窗口刷新当前页面的状态栏文本。</summary>
    private void OnDatabaseChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Database.StatusMessage)) OnPropertyChanged(nameof(StatusMessage));
    }
    private void OnTeachConfigChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(TeachPointConfig.Status)) OnPropertyChanged(nameof(StatusMessage));
    }
    /// <summary>在界面时钟触发时通知状态栏刷新当前时间。</summary>
    private void OnClockTick(object? sender, EventArgs args) => OnPropertyChanged(nameof(CurrentTime));
    /// <summary>停止界面时钟并解除时钟和各维护页面的事件订阅，释放主窗口持有的回调。</summary>
    public void Dispose()
    {
        _clockTimer.Stop();_clockTimer.Tick -= OnClockTick;
        SpeedConfig.PropertyChanged -= OnDatabaseChanged;
        AxisConfig.PropertyChanged -= OnDatabaseChanged;
        IoConfig.PropertyChanged -= OnDatabaseChanged;
        SolenoidValveConfig.PropertyChanged -= OnDatabaseChanged;
        TeachPointConfig.PropertyChanged -= OnTeachConfigChanged;
        Database.PropertyChanged -= OnDatabaseChanged;
        MainMenuConfig.PropertyChanged -= OnDatabaseChanged;
    }
    #endregion
}
