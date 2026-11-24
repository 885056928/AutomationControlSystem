using BasicConfig.Services;
using Common.Models;
using Motion.Services;
using Motion.MainModules;
using Motion.Models;
using Main.Startup;
using RunTimeData.Services;
using RunTimeData.Models;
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
        SolenoidValve = new SolenoidValveViewModel(_motionSession, CanOperateSolenoidValve);
        SolenoidValve.PropertyChanged += OnSolenoidValveChanged;
        TeachControl = new TeachControlViewModel(_motionSession, CanOperateTeachControl);
        TeachControl.PropertyChanged += OnTeachControlChanged;
        ModuleTest = new ModuleTestViewModel(Modules, userService, CanTestModules, logService);
        ModuleTest.PropertyChanged += OnModuleTestChanged;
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
        SpecialActionCommand = new AsyncRelayCommand(
            ExecuteSpecialActionAsync,
            CanExecuteSpecialAction,
            ReportSpecialActionError);

        ConfirmEndFeedingCommand = new AsyncRelayCommand(
            ExecuteConfirmEndFeedingAsync,
            CanConfirmEndFeeding,
            ReportSpecialActionError);
        CancelEndFeedingCommand = new RelayCommand(ExecuteCancelEndFeeding);

        RefreshAccess();
        _userService.AccessChanged += OnAccessChanged;

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += OnClockTick;
        _clockTimer.Tick += OnProductInfoReadbackTick;
        _clockTimer.Tick += OnManualPageReadbackTick;
        _motionSession.PropertyChanged += OnProductInfoMotionChanged;
        _clockTimer.Start();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性

    private readonly MotionControlSessionViewModel _motionSession;
    private bool _productInfoReadbackPending;
    public ProductInfoViewModel ProductInfo { get; } = new();
    private Task? _motionInitializationTask;
    private Task? _motionShutdownTask;
    private bool _modulesInitialized;
    private bool _isResetting;
    private bool _hasCompletedReset;
    private bool _isRunActive;
    private bool _isEndFeedingConfirmationOpen;
    private bool _isEndingProduction;
    private bool _endFeedingRequested;
    public bool IsEndFeedingConfirmationOpen
    {
        get => _isEndFeedingConfirmationOpen;
        private set
        {
            if (SetProperty(ref _isEndFeedingConfirmationOpen, value))
            {
                // 确认可执行条件依赖弹窗状态，打开时必须通知按钮，避免保留关闭时的禁用结果。
                (ConfirmEndFeedingCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }
    private long _runCompletionBaseline;
    private bool _resetCompleted;
    private Task? _resetTask;
    private CancellationTokenSource? _resetWaitCancellation;
    private static readonly TimeSpan ResetStatePollInterval = TimeSpan.FromMilliseconds(50);
    private TaskCompletionSource? _resetCompletionDismissed;
    private bool _motionClosing;
    private string _motionStartupKey = "Motion_StartupPending";
    private string _motionStartupDetail = string.Empty;
    public string MotionStartupMessage => LanguageManager.GetString(_motionStartupKey) + _motionStartupDetail;
    /// <summary>当前登录会话的公共模块集合，构造不启动线程，关闭时先于运控资源释放。</summary>
    public ModuleCollection Modules { get; }
    /// <summary>模块已完整释放；模块释放失败时窗口应保留，避免仍有业务线程依赖控制器。</summary>
    public bool AreModulesReleased { get; private set; }
    /// <summary>主界面可显示的运行就绪状态，与当前角色是否具有复位/开始权限分开判断。</summary>
    public bool IsStartupReady => _modulesInitialized && !_motionClosing && !_sessionEnded
        && Modules[ModuleNames.MainModule].IsRunning;
    /// <summary>本轮运行已受理且尚未完成，包括协作暂停期间。</summary>
    public bool IsRunActive
    {
        get => _isRunActive;
        private set
        {
            if (SetProperty(ref _isRunActive, value))
            {
                OnPropertyChanged(nameof(StartButtonText));
                UpdateProductInfo();
            }
        }
    }

    public string StartButtonText => LanguageManager.GetString(
        !IsRunActive ? "Right_Start" : ((MainModule)Modules[ModuleNames.MainModule]).IsRunPaused ? "Right_Continue" : "Right_Pause");

    /// <summary>复位及完成提示期间保持弹窗打开，避免重复操作。</summary>
    public bool IsResetting
    {
        get => _isResetting;
        private set
        {
            if (SetProperty(ref _isResetting, value)) NotifyResetDialogState();
        }
    }
    /// <summary>回零尚未完成时显示等待弹窗。</summary>
    public bool IsResetInProgress => IsResetting && !_resetCompleted;
    /// <summary>本轮回零已完成，显示独立完成弹窗至三秒停留结束。</summary>
    public bool IsResetCompleted => IsResetting && _resetCompleted;

    /// <summary>统一复位弹窗正文，完成后切换为结果提示并保留三秒。</summary>
    public string ResetDialogMessage => LanguageManager.GetString(
        _resetCompleted ? "Module_ResetCompleted" : "Module_ResetInProgress");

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
    public SolenoidValveViewModel SolenoidValve { get; }
    public TeachControlViewModel TeachControl { get; }
    public ModuleTestViewModel ModuleTest { get; }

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
                TeachControl.SetActive(value?.PageKey == "TeachControl");
                // 页面进入时加载对应配置，周期回读由各页面按需触发。
                if (value?.PageKey == "AxisControl") AxisControl.RefreshCommand.Execute(null);
                else if (value?.PageKey == "IOControl") IoControl.RefreshCommand.Execute(null);
                else if (value?.PageKey == "SolenoidValve") SolenoidValve.ReloadConfiguration();
                OnPropertyChanged(nameof(SelectedMenuItem));
            }
        }
    }

    #endregion

    #region 命令

    public ICommand ConfirmEndFeedingCommand { get; }
    public ICommand CancelEndFeedingCommand { get; }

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

    /// <summary>登录成功后、显示主窗口前调用；复用同一任务，防止重复建立 Runtime 连接。</summary>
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
            var devices = new ModuleDeviceContextLoader(_logService).Load(_motionSession.Manager);
            main.Initialize(Modules, devices);
            _logService?.Operation("主模块及一级模块初始化完成", "ModuleStartup", new { ModuleCount = main.Modules.Count });
            _modulesInitialized = true;
            RefreshSpecialActionAvailability();
        }
        catch (Exception error)
        {
            _modulesInitialized = false;
            RefreshSpecialActionAvailability();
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
        ModuleTest.BeginShutdown();
        TeachControl.CancelMotion();
        _resetWaitCancellation?.Cancel();
        _modulesInitialized = false;
        RefreshSpecialActionAvailability();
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
            await ModuleTest.ActiveTask;
            AreModulesReleased = true;
            _logService?.Operation("主模块及业务模块退出完成", "ModuleStartup");
            await _motionSession.ShutdownAsync();
            // 会话关闭会取消并等待启动连接，再等主窗口启动流程完成反馈，避免关闭后继续更新界面或写日志。
            if (_motionInitializationTask is not null) await _motionInitializationTask;
            if (_resetTask is not null) await _resetTask;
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
        _modulesInitialized = false;
        _motionClosing = true;
        _resetWaitCancellation?.Cancel();
        RefreshSpecialActionAvailability();
        AxisControl.Dispose();
        IoControl.Dispose();
        SolenoidValve.PropertyChanged -= OnSolenoidValveChanged;
        SolenoidValve.Dispose();
        TeachControl.PropertyChanged -= OnTeachControlChanged;
        TeachControl.Dispose();
        ModuleTest.PropertyChanged -= OnModuleTestChanged;
        ModuleTest.Dispose();
        _motionSession.PropertyChanged -= OnProductInfoMotionChanged;
        _motionSession.DetachNotifications();
        _clockTimer.Stop();
        _clockTimer.Tick -= OnClockTick;
        _clockTimer.Tick -= OnProductInfoReadbackTick;
        _clockTimer.Tick -= OnManualPageReadbackTick;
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
        RefreshSpecialActionAvailability();
        _logService?.Operation("触发重新登录", "MainWindow");
        ReloginRequested?.Invoke(this, EventArgs.Empty);
    }

    private bool CanTestModules() => CanUseManualMachineControls() && !SolenoidValve.IsActuating && !TeachControl.IsMotionInterlocked;

    private bool CanOperateSolenoidValve() => CanUseManualMachineControls() && !ModuleTest.IsBusy && !TeachControl.IsMotionInterlocked;

    private bool CanOperateTeachControl() => CanUseManualMachineControls() && !ModuleTest.IsBusy && !SolenoidValve.IsActuating;

    private bool CanUseManualMachineControls() => IsStartupReady && !IsRunActive && !IsResetting && !_motionClosing && !_sessionEnded;

    private void OnSolenoidValveChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SolenoidValve.IsActuating)) RefreshSpecialActionAvailability();
    }

    private void OnTeachControlChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(TeachControl.IsMotionInterlocked)) RefreshSpecialActionAvailability();
    }

    private void OnModuleTestChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ModuleTest.IsBusy)) RefreshSpecialActionAvailability();
    }

    /// <summary>特殊功能保留权限检查；回零和开始还要求主模块初始化完成且线程仍存活。</summary>
    private bool CanExecuteSpecialAction(object? parameter)
    {
        var action = parameter?.ToString() ?? string.Empty;
        if (_motionClosing || _sessionEnded || _isEndingProduction || !CanAccess(action)) return false;
        if ((ModuleTest.IsBusy || SolenoidValve.IsActuating || TeachControl.IsMotionInterlocked) && action is ("Reset" or "Start" or "SingleStep")) return false;
        if (action == "StopFeeding") return IsStartupReady && !IsResetting && IsRunActive
            && ((MainModule)Modules[ModuleNames.MainModule]).IsRunPaused;
        if (action == "Reset") return IsStartupReady && !IsResetting && !IsRunActive;
        if (action == "SingleStep") return IsStartupReady && !IsResetting && IsRunActive
            && ((MainModule)Modules[ModuleNames.MainModule]).IsRunPaused
            && !((MainModule)Modules[ModuleNames.MainModule]).IsSingleCyclePending;
        return action != "Start" || IsStartupReady && !IsResetting && _hasCompletedReset;
    }

    /// <summary>执行时重新检查权限和生命周期，将整机复位及开始路由到当前主模块。</summary>
    private async Task ExecuteSpecialActionAsync(object? parameter)
    {
        var action = parameter?.ToString() ?? "Unknown";
        if (!CanExecuteSpecialAction(parameter)) return;
        if (action == "StopFeeding")
        {
            IsEndFeedingConfirmationOpen = true;
            return;
        }
        if (action == "Reset")
        {
            _resetTask = ResetMainModuleAsync();
            await _resetTask;
            return;
        }
        if (action == "Start")
        {
            await ExecuteStartOrPauseAsync();
            return;
        }
        if (action == "SingleStep")
        {
            ExecuteSingleStep();
            return;
        }
        _logService?.Operation($"触发特殊功能：{action}", "MainWindow", new { Action = action });
    }

    private bool CanConfirmEndFeeding(object? parameter)
    {
        return IsEndFeedingConfirmationOpen && CanExecuteSpecialAction("StopFeeding");
    }

    private void ExecuteCancelEndFeeding(object? parameter)
    {
        _endFeedingRequested = false;
        IsEndFeedingConfirmationOpen = false;
        _motionStartupKey = "Module_RunPaused";
        _motionStartupDetail = string.Empty;
        OnPropertyChanged(nameof(MotionStartupMessage));
    }

    /// <summary>确认只记录结束意图，维持暂停，必须再次点击继续才真正结束生产。</summary>
    private Task ExecuteConfirmEndFeedingAsync(object? parameter)
    {
        if (!CanConfirmEndFeeding(parameter)) return Task.CompletedTask;
        _endFeedingRequested = true;
        IsEndFeedingConfirmationOpen = false;
        _motionStartupKey = "Module_EndFeedingRequested";
        _motionStartupDetail = string.Empty;
        OnPropertyChanged(nameof(MotionStartupMessage));
        _logService?.Operation("已确认结束上料，等待点击继续结束生产流程", "MainWindow");
        return Task.CompletedTask;
    }

    /// <summary>继续时消费结束请求，等待全部模块空闲后才恢复开始按钮。</summary>
    private async Task EndProductionAsync()
    {
        var main = (MainModule)Modules[ModuleNames.MainModule];
        if (!main.EndProduction()) return;
        _isEndingProduction = true;
        _motionStartupKey = "Module_UnloadingRequested";
        _motionStartupDetail = string.Empty;
        OnPropertyChanged(nameof(MotionStartupMessage));
        _logService?.Operation("结束上料已受理，等待当前循环及下料完成", "MainWindow");
        RefreshSpecialActionAvailability();
        try
        {
            while (!main.IsProductionIdle)
            {
                if (_motionClosing || _sessionEnded) return;
                if (!main.IsRunning) throw new InvalidOperationException("主模块已停止，无法完成下料。", main.LastException);
                await Task.Delay(ResetStatePollInterval);
            }
            SynchronizeRunState();
        }
        finally
        {
            _isEndingProduction = false;
            RefreshSpecialActionAvailability();
        }
    }

    /// <summary>运行已开始后执行至本轮循环末尾并暂停，不重复排队尚未完成的单步。</summary>
    private void ExecuteSingleStep()
    {
        if (SynchronizeRunState()) return;
        var main = (MainModule)Modules[ModuleNames.MainModule];
        if (!main.RequestSingleCycle()) return;
        _motionStartupKey = "Module_SingleCycleRequested";
        _motionStartupDetail = string.Empty;
        OnPropertyChanged(nameof(MotionStartupMessage));
        OnPropertyChanged(nameof(StartButtonText));
        _logService?.Operation("主模块单步运行至本轮循环结束后暂停", "MainWindow");
        (SpecialActionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    /// <summary>开始后改为暂停；暂停只阻止下一轮动作，恢复时保留当前阶段。</summary>
    private async Task ExecuteStartOrPauseAsync()
    {
        // 此次旧“暂停”点击若遇到已完成流程，仅同步状态，不误启动下一轮。
        if (SynchronizeRunState()) return;
        var main = (MainModule)Modules[ModuleNames.MainModule];
        if (IsRunActive)
        {
            // 结束请求不恢复任何旋转动作，继续按钮在此分流为结束本轮生产。
            if (main.IsRunPaused && _endFeedingRequested)
            {
                await EndProductionAsync();
                return;
            }
            main.SetRunPaused(!main.IsRunPaused);
            OnPropertyChanged(nameof(StartButtonText));
            _motionStartupKey = main.IsRunPaused ? "Module_RunPaused" : "Module_RunResumed";
            _motionStartupDetail = string.Empty;
            OnPropertyChanged(nameof(MotionStartupMessage));
            _logService?.Operation(main.IsRunPaused ? "主模块请求暂停" : "主模块继续运行", "MainWindow");
            RefreshSpecialActionAvailability();
            return;
        }
        _endFeedingRequested = false;
        _runCompletionBaseline = main.RotationCompletionCount;
        main.SetRunPaused(false);
        if (RequestMainModuleState("Start", ModuleState.Rotating))
        {
            IsRunActive = true;
            (SpecialActionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            SolenoidValve.RefreshAccess();
            TeachControl.RefreshAccess();
        }
    }

    /// <summary>复用主界面时钟确认本轮完成或退出，避免误读上一次运行完成状态。</summary>
    private bool SynchronizeRunState()
    {
        if (!IsRunActive) return false;
        var main = (MainModule)Modules[ModuleNames.MainModule];
        var completed = main.RotationCompletionCount > _runCompletionBaseline &&
            main.IsProductionIdle;
        var failed = main.LastProductionError is not null && main.IsProductionIdle;
        if (!completed && !failed && main.IsRunning && !_motionClosing && !_sessionEnded) return false;
        IsRunActive = false;
        _endFeedingRequested = false;
        _isEndingProduction = false;
        if (_motionClosing || _sessionEnded) return true;
        if (completed)
        {
            _motionStartupKey = "Module_RunCompleted";
            _motionStartupDetail = string.Empty;
            OnPropertyChanged(nameof(MotionStartupMessage));
            _logService?.Operation("主模块运行流程完成", "MainWindow");
        }
        else
        {
            ReportSpecialActionError(main.LastProductionError ?? new InvalidOperationException(LanguageManager.GetString("Module_RunStopped"), main.LastException));
        }
        return true;
    }

    /// <summary>仅请求主模块状态切换，动作由循环线程执行，不在界面线程直接调用设备动作。</summary>
    private bool RequestMainModuleState(string action, ModuleState state)
    {
        try
        {
            Modules[ModuleNames.MainModule].ChangeState(state);
            _logService?.Operation($"触发特殊功能：{action}", "MainWindow",
                new { Action = action, Module = ModuleNames.MainModule, State = state.ToString() });
            // 状态切换在下一轮应用，提示请求已受理，不把设备动作报告为完成。
            _motionStartupKey = state == ModuleState.Homing ? "Module_HomeRequested" : "Module_RunRequested";
            _motionStartupDetail = string.Empty;
            OnPropertyChanged(nameof(MotionStartupMessage));
            return true;
        }
        catch (InvalidOperationException error)
        {
            _motionStartupKey = "Module_CommandFailed";
            _motionStartupDetail = error.Message;
            OnPropertyChanged(nameof(MotionStartupMessage));
            _logService?.Alarm("主模块流程切换失败", "MainWindow",
                new { Action = action, Module = ModuleNames.MainModule, State = state.ToString() }, error);
            RefreshSpecialActionAvailability();
            return false;
        }
    }

    /// <summary>等待本次回零完成，成功提示显示三秒后自动关闭；退出可取消等待。</summary>
    private async Task ResetMainModuleAsync()
    {
        var main = (MainModule)Modules[ModuleNames.MainModule];
        var previousCompletionCount = main.HomeCompletionCount;
        using var cancellation = new CancellationTokenSource();
        _resetWaitCancellation = cancellation;
        Exception? failure = null;
        try
        {
            // 每次复位重新取得运行资格，失败不能沿用之前的成功记录；该标记不持久化。
            _hasCompletedReset = false;
            if (!RequestMainModuleState("Reset", ModuleState.Homing)) return;
            _resetCompleted = false;
            NotifyResetDialogState();
            IsResetting = true;
            RefreshSpecialActionAvailability();
            while (true)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                // 再次复位时原状态可能仍是回零完成，必须确认本次流程确实执行过。
                if (main.HomeCompletionCount > previousCompletionCount && main.State == ModuleState.HomingCompleted) break;
                if (!main.IsRunning)
                {
                    throw new InvalidOperationException(LanguageManager.GetString("Module_ResetStopped"), main.LastException);
                }
                await Task.Delay(ResetStatePollInterval, cancellation.Token);
            }
            _hasCompletedReset = true;
            _motionStartupKey = "Module_ResetCompleted";
            _motionStartupDetail = string.Empty;
            OnPropertyChanged(nameof(MotionStartupMessage));
            _logService?.Operation("主模块回零流程完成", "MainWindow");
            _resetCompletionDismissed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _resetCompleted = true;
            NotifyResetDialogState();
            // 展示时长交给定时控件，从实际显示开始计时；手动关闭及退出均可及时结束等待。
            await _resetCompletionDismissed.Task.WaitAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // 关闭时取消回零等待或成功提示停留；仅真实完成的回零才会在此前记录成功。
        }
        catch (Exception error)
        {
            // 在本次复位边界保留失败，关闭等待框后反馈，已处理的错误不再次破坏程序退出。
            failure = error;
        }
        finally
        {
            _resetWaitCancellation = null;
            _resetCompletionDismissed = null;
            IsResetting = false;
            RefreshSpecialActionAvailability();
        }
        if (failure is not null) ReportSpecialActionError(failure);
    }

    /// <summary>完成提示自动或手动关闭后结束提示等待；回零尚未完成时不会中断设备流程。</summary>
    public void DismissResetCompletion()
    {
        if (IsResetCompleted) _resetCompletionDismissed?.TrySetResult();
    }

    /// <summary>先关闭等待弹窗再显示完成弹窗，避免两个模态层同时拦截输入。</summary>
    private void NotifyResetDialogState()
    {
        OnPropertyChanged(nameof(ResetDialogMessage));
        OnPropertyChanged(nameof(IsResetInProgress));
        OnPropertyChanged(nameof(IsResetCompleted));
    }

    /// <summary>异步按钮操作在命令边界反馈异常，等待框已由流程 finally 关闭。</summary>
    private void ReportSpecialActionError(Exception error)
    {
        _motionStartupKey = "Module_CommandFailed";
        _motionStartupDetail = error.Message;
        OnPropertyChanged(nameof(MotionStartupMessage));
        _logService?.Alarm("主界面模块操作失败", "MainWindow", exception: error);
    }

    /// <summary>初始化、关闭及已有时钟刷新时重新评估按钮，线程故障后也能更新可用状态。</summary>
    private void RefreshSpecialActionAvailability()
    {
        SynchronizeRunState();
        UpdateProductInfo();
        // 单步完成后的暂停由模块线程设置，复用时钟把按钮同步为“继续”。
        OnPropertyChanged(nameof(StartButtonText));
        (SpecialActionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (ConfirmEndFeedingCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        ModuleTest.RefreshAccess();
        SolenoidValve.RefreshAccess();
        TeachControl.RefreshAccess();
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
        RefreshSpecialActionAvailability();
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
        RefreshSpecialActionAvailability();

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
        ProductInfo.RefreshDisplay();
        OnPropertyChanged(nameof(RecipeStatusMessage));
        OnPropertyChanged(nameof(MotionStartupMessage));
        OnPropertyChanged(nameof(ResetDialogMessage));
        OnPropertyChanged(nameof(StartButtonText));
        foreach (var menuItem in MenuItems)
        {
            menuItem.RefreshLocalization();
        }

        OnPropertyChanged(nameof(SelectedMenuItem));
        OnPropertyChanged(nameof(SelectedSubMenuItem));
    }

    /// <summary>只统计已进入运行会话的时间，并区分设备动作、待机、报警和回读未确认。</summary>
    private void UpdateProductInfo()
    {
        var main = (MainModule)Modules[ModuleNames.MainModule];
        var activity = GetEquipmentActivity(main);
        var produced = main.ProducedUnits;
        ProductInfo.Update(activity, produced > 0 ? produced : null);
    }

    private EquipmentActivity GetEquipmentActivity(MainModule main)
    {
        if (!_modulesInitialized || _motionClosing || _sessionEnded) return EquipmentActivity.NotReady;
        var snapshot = _motionSession.Snapshot;
        var confirmed = _motionSession.IsConnected && _motionSession.IsStateConfirmed;
        if (main.LastProductionError is not null || Modules.Values.Any(module => module.LastException is not null)
            || _motionSession.Manager.ConnectionState == MotionConnectionState.Fault
            || (confirmed && (snapshot.EmergencyStopActive || snapshot.Axes.Any(axis =>
                axis.AlarmCode != 0 || axis.DriveAlarmCode > 0 || axis.DriveAlarmActive == true))))
        {
            return EquipmentActivity.Alarm;
        }
        if (!confirmed && !string.IsNullOrEmpty(_motionSession.ControllerName)) return EquipmentActivity.Unconfirmed;
        if (IsRunActive && !main.IsRunPaused) return EquipmentActivity.Production;
        if (IsResetInProgress || ModuleTest.IsBusy || (confirmed && snapshot.IsRunning)) return EquipmentActivity.Setup;
        return EquipmentActivity.Standby;
    }

    private void OnProductInfoMotionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(_motionSession.Snapshot) or nameof(_motionSession.IsStateConfirmed))
        {
            if (_clockTimer.Dispatcher.CheckAccess()) UpdateProductInfo();
            else _clockTimer.Dispatcher.BeginInvoke(UpdateProductInfo);
        }
    }

    // 仅产品信息页需要主动更新回读，沿用运控会话的串行与关闭规则，不新建控制器。
    private async void OnProductInfoReadbackTick(object? sender, EventArgs args)
    {
        if (!IsStartupReady || SelectedSubMenuItem?.PageKey != "ProductInfo" || !_motionSession.IsConnected
            || _motionSession.IsBusy || _productInfoReadbackPending) return;

        _productInfoReadbackPending = true;
        try
        {
            await _motionSession.RefreshReadbackAsync("ProductInfo");
        }
        catch (Exception error)
        {
            _logService?.Alarm("产品信息运控回读失败", "ProductInfo", exception: error);
        }
        finally
        {
            _productInfoReadbackPending = false;
        }
    }

    private async void OnManualPageReadbackTick(object? sender, EventArgs args)
    {
        var page = SelectedSubMenuItem?.PageKey;
        if (!IsStartupReady || page is not ("SolenoidValve" or "TeachControl")) return;
        try
        {
            if (page == "SolenoidValve") await SolenoidValve.RefreshReadbackAsync();
            else await TeachControl.RefreshReadbackAsync();
        }
        catch (Exception error)
        {
            _logService?.Alarm("手动控制页面状态回读失败", page, exception: error);
        }
    }

    #endregion
}
