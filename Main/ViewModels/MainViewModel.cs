using BasicConfig.Services;
using Common.Models;
using Motion.Services;
using Motion.MainModules;
using Motion.Models;
using Main.Startup;
using RunTimeData.Services;
using Pages.ViewModels;
using Common.Mvvm;
using Common.Logging;
using System.Windows.Input;
using System.Windows.Threading;
using Language.Services;
using Common.Services;
using RecipeConfig.Services;
using RecipeConfig.Models;
using System.Collections.ObjectModel;

namespace Main.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    public MainViewModel(string username, IUserService userService)
        : this(username, userService, null, null)
    {
    }

    public MainViewModel(string username, IUserService userService, RecipeConfigService? recipeConfigService)
        : this(username, userService, recipeConfigService, null)
    {
    }

    public MainViewModel(
        string username,
        IUserService userService,
        RecipeConfigService? recipeConfigService,
        ILogService? logService)
        : this(username, userService, recipeConfigService, logService, null)
    {
    }

    public MainViewModel(
        string username,
        IUserService userService,
        RecipeConfigService? recipeConfigService,
        ILogService? logService,
        AppConfigService? appConfigService,
        MotionControlManager? motionManager = null,
        AppMenuConfigService? menuConfigService = null)
    {
        // 配置先加载并校验，失败时不创建后续订阅和运控资源；菜单显示不能扩大用户权限。
        _allMenuItems = (menuConfigService ?? new AppMenuConfigService(defaultFactory: AppMenuDefaults.CreateMain)).Load().Menus;
        Modules = new ModuleCollection();
        _logService = logService;
        _userService = userService;
        _motionSession = new MotionControlSessionViewModel(
            motionManager ?? new MotionControlManager(new ConfiguredMotionController(new MotionStartupConfiguration().CreateDefaultRegistrations), new RuntimeDataStore()), userService, logService);
        AxisControl = new AxisControlViewModel(_motionSession);
        IoControl = new IoControlViewModel(_motionSession);
        _recipeConfigService = recipeConfigService;
        if (recipeConfigService is not null) RefreshCurrentRecipeName(recipeConfigService);
        Username = string.IsNullOrWhiteSpace(username) ? "operator" : username.Trim();
        WelcomeMessage = $"欢迎回来，{Username}";
        UserManagement = new UserManagementViewModel(userService, Username, _logService);
        LogManagement = new LogManagementViewModel(_logService, appConfigService, userService);
        PermissionManagement = new PermissionManagementViewModel(userService, _logService);
        PathManagement = new PathManagementViewModel(appConfigService, userService, _logService);
        PathManagement.PathsSaved += OnPathsSaved;
        ReloginCommand = new RelayCommand(
            ExecuteRelogin);
        SpecialActionCommand = new RelayCommand(
            ExecuteSpecialAction,
            CanExecuteSpecialAction);

        RefreshAccess();
        _userService.AccessChanged += OnAccessChanged;

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += OnClockTick;
        _clockTimer.Start();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

    private readonly MotionControlSessionViewModel _motionSession;
    private Task? _motionInitializationTask;
    private Task? _motionShutdownTask;
    private bool _motionClosing;
    private string _motionStartupKey = "Motion_StartupPending";
    private string _motionStartupDetail = string.Empty;
    public string MotionStartupMessage => LanguageManager.GetString(_motionStartupKey) + _motionStartupDetail;
    /// <summary>当前登录会话的公共模块集合，构造不启动线程，关闭时先于运控资源释放。</summary>
    public ModuleCollection Modules { get; }
    /// <summary>模块已完整释放；模块释放失败时窗口应保留，避免仍有业务线程依赖控制器。</summary>
    public bool AreModulesReleased { get; private set; }
    private readonly DispatcherTimer _clockTimer;
    private readonly ILogService? _logService;
    private BasicConfigService? _basicConfigService;
    private RecipeConfigService? _recipeConfigService;
    private RecipeDefinition? _selectedRecipe;
    private string? _recipeStatusKey;
    private bool _refreshingRecipes;
    private MenuItemViewModel? _selectedMenuItem;
    private readonly IUserService _userService;
    private readonly IReadOnlyList<AppMenuItem> _allMenuItems;
    private bool _sessionEnded;
    private int _accessRefreshTicks;
    private SubMenuItemViewModel? _selectedSubMenuItem;
    private string _batchNumber = "--";
    private string _waferNumber = "--";
    private string _tapeNumber = "--";

    public event EventHandler? ReloginRequested;

    public string Username { get; }

    public string WelcomeMessage { get; }

    public string CurrentTime => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    public ObservableCollection<RecipeDefinition> Recipes { get; } = [];
    public string CurrentRecipeName => SelectedRecipe?.Name ?? "--";
    public string RecipeStatusMessage => _recipeStatusKey is null ? string.Empty : LanguageManager.GetString(_recipeStatusKey);
    public bool CanSwitchRecipe => _recipeConfigService is not null && Recipes.Any(recipe => recipe.IsEnabled) && CanAccess("SwitchRecipe");

    public RecipeDefinition? SelectedRecipe
    {
        get => _selectedRecipe;
        set
        {
            if (_refreshingRecipes || value?.Id == _selectedRecipe?.Id) return;
            if (value is null || !Recipes.Contains(value) || !value.IsEnabled || !CanSwitchRecipe)
            {
                _recipeStatusKey = "Right_RecipeSwitchDenied";
                NotifyRecipeSelection();
                return;
            }
            try
            {
                _recipeConfigService!.ActivateRecipe(value.Id);
                _selectedRecipe = value;
                _recipeStatusKey = null;
                _logService?.Operation("切换当前配方", "MainWindow", new { RecipeId = value.Id, value.Name });
            }
            catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _recipeStatusKey = "Right_RecipeSwitchFailed";
            }
            NotifyRecipeSelection();
        }
    }

    public string BatchNumber
    {
        get => _batchNumber;
        private set => SetProperty(ref _batchNumber, value);
    }

    public string WaferNumber
    {
        get => _waferNumber;
        private set => SetProperty(ref _waferNumber, value);
    }

    public string TapeNumber
    {
        get => _tapeNumber;
        private set => SetProperty(ref _tapeNumber, value);
    }

    public ObservableCollection<MenuItemViewModel> MenuItems { get; } = [];

    public bool CanViewDeviceParameters => CanAccess("DeviceParametersView");
    public bool CanViewRecipeParameters => CanAccess("RecipeParametersView");
    public bool HasAvailablePages => MenuItems.Count > 0;
    public PermissionManagementViewModel PermissionManagement { get; }
    public PathManagementViewModel PathManagement { get; }

    public AxisControlViewModel AxisControl { get; }
    public IoControlViewModel IoControl { get; }

    public UserManagementViewModel UserManagement { get; }

    public LogManagementViewModel LogManagement { get; }

    public MenuItemViewModel? SelectedMenuItem
    {
        get => _selectedMenuItem;
        set
        {
            if (value is not null && !MenuItems.Contains(value)) return;
            if (SetProperty(ref _selectedMenuItem, value))
            {
                _logService?.Operation("切换一级菜单", "MainNavigation", new { Menu = value?.TitleKey });
                SelectedSubMenuItem = value?.SubMenuItems.FirstOrDefault();
            }
        }
    }

    public SubMenuItemViewModel? SelectedSubMenuItem
    {
        get => _selectedSubMenuItem;
        set
        {
            if (value is not null && (!CanAccess(value.PageKey) || !MenuItems.Any(menu => menu.SubMenuItems.Contains(value)))) return;
            if (SetProperty(ref _selectedSubMenuItem, value))
            {
                _logService?.Operation("切换二级菜单", "MainNavigation", new { Page = value?.PageKey });
                // 页面进入时读取实际规格和状态；不自动连接，也不启动周期轮询。
                if (value?.PageKey == "AxisControl") AxisControl.RefreshCommand.Execute(null);
                else if (value?.PageKey == "IOControl") IoControl.RefreshCommand.Execute(null);
                OnPropertyChanged(nameof(SelectedMenuItem));
            }
        }
    }

    #endregion

    #region 命令

    public ICommand ReloginCommand { get; }

    public ICommand SpecialActionCommand { get; }

    #endregion

    #region 方法

    /// <summary>通知当前配方及状态变化，并在本轮绑定结束后恢复实际生效的选择。</summary>
    private void NotifyRecipeSelection()
    {
        OnPropertyChanged(nameof(SelectedRecipe));
        OnPropertyChanged(nameof(CurrentRecipeName));
        OnPropertyChanged(nameof(RecipeStatusMessage));
        // 双向绑定可能仍在回传被拒绝的选项，等本轮绑定完成后再恢复已生效的配方选择。
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.DataBind,
            new Action(() => OnPropertyChanged(nameof(SelectedRecipe))));
    }

    /// <summary>从指定配置服务重新加载配方和当前选择，刷新期间避免触发配方切换保存。</summary>
    public void RefreshCurrentRecipeName(RecipeConfigService service)
    {
        _recipeConfigService = service;
        // 刷新集合触发的选择变化不应被当作用户切换配方，避免重复保存。
        _refreshingRecipes = true;
        try
        {
            var configuration = service.Load();
            Recipes.Clear();
            foreach (var recipe in configuration.Recipes) Recipes.Add(recipe);
            _selectedRecipe = Recipes.FirstOrDefault(recipe => recipe.Id == configuration.ActiveRecipeId);
            _recipeStatusKey = Recipes.Count == 0 ? "Right_NoRecipes" : null;
        }
        catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException)
        {
            _recipeStatusKey = "Right_RecipeLoadFailed";
        }
        finally
        {
            _refreshingRecipes = false;
        }
        OnPropertyChanged(nameof(CanSwitchRecipe));
        NotifyRecipeSelection();
    }
    /// <summary>查询当前用户是否拥有指定功能的访问权限。</summary>
    public bool CanAccess(string permission) => _userService.HasPermission(permission);

    /// <summary>检查当前会话能否退出；有权编辑但尚未保存权限变更时转到权限页提示处理。</summary>
    public bool CanLeaveSession()
    {
        if (!PermissionManagement.HasAnyChanges || !CanAccess("PermissionManagement")) return true;
        SelectedMenuItem = MenuItems.FirstOrDefault(menu => menu.SubMenuItems.Any(page => page.PageKey == "PermissionManagement"));
        SelectedSubMenuItem = SelectedMenuItem?.SubMenuItems.FirstOrDefault(page => page.PageKey == "PermissionManagement");
        PermissionManagement.ShowUnsavedWarning();
        return false;
    }

    /// <summary>从已保存的设备配置刷新主界面编号，取消编辑时不调用。</summary>
    public void RefreshTraceabilityNumbers(BasicConfigService service)
    {
        var configuration = service.Load();
        _basicConfigService = service;
        SetTraceabilityNumbers(
            configuration.Parameters.FirstOrDefault(p => p.Key == "BatchNumber")?.Value,
            configuration.Parameters.FirstOrDefault(p => p.Key == "WaferNumber")?.Value,
            configuration.Parameters.FirstOrDefault(p => p.Key == "TapeNumber")?.Value);
    }

    /// <summary>更新主界面批次、晶圆和编带编号，将空值统一显示为占位符并记录变更。</summary>
    public void SetTraceabilityNumbers(string? batchNumber, string? waferNumber, string? tapeNumber)
    {
        BatchNumber = NormalizeTraceabilityNumber(batchNumber);
        WaferNumber = NormalizeTraceabilityNumber(waferNumber);
        TapeNumber = NormalizeTraceabilityNumber(tapeNumber);
        _logService?.Process("追溯编号更新", "MainWindow", new { BatchNumber, WaferNumber, TapeNumber });
    }

    /// <summary>由主窗口首次完成显示后调用；复用同一任务，防止重复建立 Runtime 连接。</summary>
    public Task InitializeMotionAsync() => _motionInitializationTask ??= InitializeMotionCoreAsync();
    /// <summary>初始化运控并确认状态后启动主模块；关闭流程开始后不再启动业务线程。</summary>
    private async Task InitializeMotionCoreAsync()
    {
        if (_motionClosing) return;
        _motionStartupKey = "Motion_StartupConnecting";
        OnPropertyChanged(nameof(MotionStartupMessage));
        _logService?.Operation("主界面初始化运控连接", "MotionStartup");
        await _motionSession.InitializeAsync();
        if (_motionClosing) return;
        var ready = _motionSession.IsConnected && _motionSession.IsStateConfirmed;
        var noDevices = !ready && _motionSession.IsStateConfirmed && string.IsNullOrEmpty(_motionSession.ControllerName)
            && string.IsNullOrEmpty(_motionSession.InitializationError);
        _motionStartupKey = ready ? "Motion_StartupConnected" : noDevices ? "Motion_StartupNoDevices" : "Motion_StartupFailed";
        _motionStartupDetail = ready ? _motionSession.ControllerName : _motionSession.InitializationError;
        OnPropertyChanged(nameof(MotionStartupMessage));
        if (ready) _logService?.Operation("主界面运控初始化完成", "MotionStartup", new { Controller = _motionSession.ControllerName });
        if ((ready || noDevices) && _userService.CurrentUser is not null)
        {
            await InitializeModulesAsync();
        }
    }

    /// <summary>登记并启动主模块与其私有模块；失败时回收已启动部分并显示真实原因。</summary>
    private async Task InitializeModulesAsync()
    {
        if (_motionClosing) return;
        try
        {
            _logService?.Operation("开始初始化主模块", "ModuleStartup");
            var main = (MainModule)Modules[ModuleNames.MainModule];
            main.Initialize(Modules);
            _logService?.Operation("主模块及一级模块初始化完成", "ModuleStartup", new { ModuleCount = main.Modules.Count });
        }
        catch (Exception error)
        {
            Exception failure = error;
            try
            {
                // 子模块可能已经启动，初始化失败后立即回收，不能仅改变界面提示。
                await Modules.DisposeAsync();
            }
            catch (Exception cleanupError)
            {
                failure = new AggregateException("主模块初始化及回收失败。", error, cleanupError);
            }
            if (!_motionClosing)
            {
                _motionStartupKey = "Module_StartupFailed";
                _motionStartupDetail = failure.Message;
                OnPropertyChanged(nameof(MotionStartupMessage));
            }
            _logService?.Alarm("主模块初始化失败", "ModuleStartup", exception: failure);
        }
    }

    /// <summary>阻止新操作，先等待模块退出，再释放运控；失败后再次调用可重试模块回收。</summary>
    public Task ShutdownMotionAsync()
    {
        _motionClosing = true;
        _motionSession.BeginShutdown();
        if (_motionShutdownTask is { IsFaulted: true } or { IsCanceled: true }) _motionShutdownTask = null;
        return _motionShutdownTask ??= ShutdownMotionCoreAsync();
    }

    /// <summary>依赖模块的线程及取消回调结束后，才允许释放底层控制器。</summary>
    private async Task ShutdownMotionCoreAsync()
    {
        try
        {
            await Modules.DisposeAsync();
            AreModulesReleased = true;
            _logService?.Operation("主模块及业务模块退出完成", "ModuleStartup");
            await _motionSession.ShutdownAsync();
            // 会话关闭会取消并等待启动连接，再等主窗口启动流程完成反馈，避免关闭后继续更新界面或写日志。
            if (_motionInitializationTask is not null) await _motionInitializationTask;
        }
        catch (Exception error)
        {
            _motionStartupKey = "Main_ShutdownFailed";
            _motionStartupDetail = error.Message;
            OnPropertyChanged(nameof(MotionStartupMessage));
            throw;
        }
    }

    /// <summary>释放各页面模型、时钟和事件订阅，解除主界面对会话通知的监听。</summary>
    public void Dispose()
    {
        AxisControl.Dispose();
        IoControl.Dispose();
        _motionSession.DetachNotifications();
        _clockTimer.Stop();
        _clockTimer.Tick -= OnClockTick;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
        LogManagement.Dispose();
        UserManagement.Dispose();
        PermissionManagement.Dispose();
        PathManagement.PathsSaved -= OnPathsSaved;
        PathManagement.Dispose();
        _userService.AccessChanged -= OnAccessChanged;
    }

    /// <summary>配置路径保存后重新读取追溯编号和配方，并重载日志设置。</summary>
    private void OnPathsSaved()
    {
        if (_basicConfigService is not null) RefreshTraceabilityNumbers(_basicConfigService);
        if (_recipeConfigService is not null) RefreshCurrentRecipeName(_recipeConfigService);
        LogManagement.ReloadSettings();
    }

    /// <summary>将主窗口操作写入统一操作日志。</summary>
    public void LogWindowAction(string action)
    {
        _logService?.Operation(action, "MainWindow");
    }
    /// <summary>确认会话允许退出后标记会话结束，并通知窗口进入重新登录流程。</summary>
    private void ExecuteRelogin(object? parameter)
    {
        if (!CanLeaveSession()) return;
        _sessionEnded = true;
        _logService?.Operation("触发重新登录", "MainWindow");
        ReloginRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>根据命令参数对应的功能权限决定特殊功能命令是否可执行。</summary>
    private bool CanExecuteSpecialAction(object? parameter)
    {
        return CanAccess(parameter?.ToString() ?? string.Empty);
    }

    /// <summary>再次核对特殊功能权限，并记录获准触发的操作。</summary>
    private void ExecuteSpecialAction(object? parameter)
    {
        var action = parameter?.ToString() ?? "Unknown";
        if (!CanAccess(action)) return;
        _logService?.Operation($"触发特殊功能：{action}", "MainWindow", new { Action = action });
    }

    /// <summary>权限变化时刷新页面访问状态，当前用户失效时仅触发一次重新登录。</summary>
    private void OnAccessChanged(object? sender, EventArgs args)
    {
        RefreshAccess();
        if (_userService.CurrentUser is null && !_sessionEnded)
        {
            _sessionEnded = true;
            ReloginRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>按菜单配置和用户权限重建可见导航，尽量保留当前页面并同步各页面授权状态。</summary>
    public void RefreshAccess()
    {
        var selectedPage = SelectedSubMenuItem?.PageKey;
        MenuItems.Clear();
        foreach (var menu in _allMenuItems)
        {
            if (!menu.IsVisible) continue;
            var pages = menu.Children.Where(page => page.IsVisible && CanAccess(page.Name))
                .Select(page => new SubMenuItemViewModel(page)).ToList();
            if (pages.Count > 0) MenuItems.Add(new MenuItemViewModel(menu, pages));
        }
        SelectedMenuItem = MenuItems.FirstOrDefault(menu => menu.SubMenuItems.Any(page => page.PageKey == selectedPage))
            ?? MenuItems.FirstOrDefault();
        SelectedSubMenuItem = SelectedMenuItem?.SubMenuItems.FirstOrDefault(page => page.PageKey == selectedPage)
            ?? SelectedMenuItem?.SubMenuItems.FirstOrDefault();
        OnPropertyChanged(nameof(CanViewDeviceParameters));
        OnPropertyChanged(nameof(CanViewRecipeParameters));
        OnPropertyChanged(nameof(CanSwitchRecipe));
        OnPropertyChanged(nameof(HasAvailablePages));
        (SpecialActionCommand as RelayCommand)?.RaiseCanExecuteChanged();
        _motionSession.RefreshAccess();
        AxisControl.RefreshAccess();
        IoControl.RefreshAccess();
        UserManagement.RefreshAuthorization();
        PermissionManagement.RefreshAccess();
        PathManagement.RefreshAccess();
        LogManagement.RefreshAccess();
    }
    /// <summary>规范追溯编号显示，移除首尾空白并为未填写编号返回占位符。</summary>
    private static string NormalizeTraceabilityNumber(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "--" : value.Trim();
    }

    /// <summary>更新时间显示，并每五次时钟回调刷新用户权限，记录刷新失败原因。</summary>
    private void OnClockTick(object? sender, EventArgs eventArgs)
    {
        OnPropertyChanged(nameof(CurrentTime));

        _accessRefreshTicks++;
        if (_accessRefreshTicks < 5)
        {
            return;
        }

        _accessRefreshTicks = 0;
        try
        {
            _userService.RefreshAccess();
        }
        catch (Exception exception)
        {
            _logService?.Alarm("权限状态刷新失败", "MainWindow", exception: exception);
        }
    }

    /// <summary>语言切换后刷新配方、运控状态及导航菜单的本地化显示。</summary>
    private void OnLanguageChanged(object? sender, EventArgs eventArgs)
    {
        OnPropertyChanged(nameof(RecipeStatusMessage));
        OnPropertyChanged(nameof(MotionStartupMessage));
        foreach (var menuItem in MenuItems)
        {
            menuItem.RefreshLocalization();
        }

        OnPropertyChanged(nameof(SelectedMenuItem));
        OnPropertyChanged(nameof(SelectedSubMenuItem));
    }

    #endregion
}
