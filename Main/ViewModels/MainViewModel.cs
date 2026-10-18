using BasicConfig.Services;
using Common.Models;
using Motion.Services;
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
    private bool _motionClosing;
    private string _motionStartupKey = "Motion_StartupPending";
    private string _motionStartupDetail = string.Empty;
    public string MotionStartupMessage => LanguageManager.GetString(_motionStartupKey) + _motionStartupDetail;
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

    private void NotifyRecipeSelection()
    {
        OnPropertyChanged(nameof(SelectedRecipe));
        OnPropertyChanged(nameof(CurrentRecipeName));
        OnPropertyChanged(nameof(RecipeStatusMessage));
        // 双向绑定可能仍在回传被拒绝的选项，等本轮绑定完成后再恢复已生效的配方选择。
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.DataBind,
            new Action(() => OnPropertyChanged(nameof(SelectedRecipe))));
    }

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
        finally { _refreshingRecipes = false; }
        OnPropertyChanged(nameof(CanSwitchRecipe));
        NotifyRecipeSelection();
    }
    public bool CanAccess(string permission) => _userService.HasPermission(permission);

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

    public void SetTraceabilityNumbers(string? batchNumber, string? waferNumber, string? tapeNumber)
    {
        BatchNumber = NormalizeTraceabilityNumber(batchNumber);
        WaferNumber = NormalizeTraceabilityNumber(waferNumber);
        TapeNumber = NormalizeTraceabilityNumber(tapeNumber);
        _logService?.Process("追溯编号更新", "MainWindow", new { BatchNumber, WaferNumber, TapeNumber });
    }

    /// <summary>由主窗口首次完成显示后调用；复用同一任务，防止重复建立 Runtime 连接。</summary>
    public Task InitializeMotionAsync() => _motionInitializationTask ??= InitializeMotionCoreAsync();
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
    }
    public Task ShutdownMotionAsync()
    {
        _motionClosing = true;
        return _motionSession.ShutdownAsync();
    }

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

    private void OnPathsSaved()
    {
        if (_basicConfigService is not null) RefreshTraceabilityNumbers(_basicConfigService);
        if (_recipeConfigService is not null) RefreshCurrentRecipeName(_recipeConfigService);
        LogManagement.ReloadSettings();
    }

    public void LogWindowAction(string action)
    {
        _logService?.Operation(action, "MainWindow");
    }
    private void ExecuteRelogin(object? parameter)
    {
        if (!CanLeaveSession()) return;
        _sessionEnded = true;
        _logService?.Operation("触发重新登录", "MainWindow");
        ReloginRequested?.Invoke(this, EventArgs.Empty);
    }

    private bool CanExecuteSpecialAction(object? parameter)
    {
        return CanAccess(parameter?.ToString() ?? string.Empty);
    }

    private void ExecuteSpecialAction(object? parameter)
    {
        var action = parameter?.ToString() ?? "Unknown";
        if (!CanAccess(action)) return;
        _logService?.Operation($"触发特殊功能：{action}", "MainWindow", new { Action = action });
    }

    private void OnAccessChanged(object? sender, EventArgs args)
    {
        RefreshAccess();
        if (_userService.CurrentUser is null && !_sessionEnded)
        {
            _sessionEnded = true;
            ReloginRequested?.Invoke(this, EventArgs.Empty);
        }
    }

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
    private static string NormalizeTraceabilityNumber(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "--" : value.Trim();
    }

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
