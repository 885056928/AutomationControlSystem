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
    #region 属性

    private readonly DispatcherTimer _clockTimer;
    private readonly ILogService? _logService;
    private BasicConfigService? _basicConfigService;
    private RecipeConfigService? _recipeConfigService;
    private RecipeDefinition? _selectedRecipe;
    private string? _recipeStatusKey;
    private bool _refreshingRecipes;
    private MenuItemViewModel? _selectedMenuItem;
    private readonly IUserService _userService;
    private readonly IReadOnlyList<MenuItemViewModel> _allMenuItems;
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
        AppConfigService? appConfigService)
    {
        _logService = logService;
        _userService = userService;
        _recipeConfigService = recipeConfigService;
        if (recipeConfigService is not null) RefreshCurrentRecipeName(recipeConfigService);
        Username = string.IsNullOrWhiteSpace(username) ? "operator" : username.Trim();
        WelcomeMessage = $"欢迎回来，{Username}";
        UserManagement = new UserManagementViewModel(userService, Username, _logService);
        LogManagement = new LogManagementViewModel(_logService, appConfigService, userService);
        PermissionManagement = new PermissionManagementViewModel(userService, _logService);
        PathManagement = new PathManagementViewModel(appConfigService, userService, _logService);
        PathManagement.PathsSaved += OnPathsSaved;
        ReloginCommand = new RelayCommand(_ =>
        {
            if (!CanLeaveSession()) return;
            _sessionEnded = true;
            _logService?.Operation("触发重新登录", "MainWindow");
            ReloginRequested?.Invoke(this, EventArgs.Empty);
        });
        SpecialActionCommand = new RelayCommand(ExecuteSpecialAction, parameter => CanAccess(parameter?.ToString() ?? string.Empty));

        _allMenuItems =
        [
            new MenuItemViewModel(
                "Menu_Home",
                "Menu_HomeDescription",
                "M2,8 L8,2 L14,8 V14 H10 V10 H6 V14 H2 Z",
                [
                    new SubMenuItemViewModel("Sub_Home_ProductInfo", "Sub_Home_ProductInfoDescription", "ProductInfo"),
                    new SubMenuItemViewModel("Sub_Home_HeightMeasurement", "Sub_Home_HeightMeasurementDescription", "HeightMeasurement"),
                    new SubMenuItemViewModel("Sub_Home_MapOverview", "Sub_Home_MapOverviewDescription", "MapOverview"),
                    new SubMenuItemViewModel("Sub_Home_Consumables", "Sub_Home_ConsumablesDescription", "Consumables"),
                    new SubMenuItemViewModel("Sub_Home_VisionInfo", "Sub_Home_VisionInfoDescription", "VisionInfo")
                ]),
            new MenuItemViewModel(
                "Menu_MotionControl",
                "Menu_MotionControlDescription",
                "M2,2 H14 V14 H2 Z M7,4 H9 V12 H7 Z M4,7 H12 V9 H4 Z",
                [
                    new SubMenuItemViewModel("Sub_Motion_AxisControl", "Sub_Motion_AxisControlDescription", "AxisControl"),
                    new SubMenuItemViewModel("Sub_Motion_IOControl", "Sub_Motion_IOControlDescription", "IOControl"),
                    new SubMenuItemViewModel("Sub_Motion_SolenoidValve", "Sub_Motion_SolenoidValveDescription", "SolenoidValve"),
                    new SubMenuItemViewModel("Sub_Motion_TeachControl", "Sub_Motion_TeachControlDescription", "TeachControl"),
                    new SubMenuItemViewModel("Sub_Motion_AIAO", "Sub_Motion_AIAODescription", "AIAO"),
                    new SubMenuItemViewModel("Sub_Motion_ConditionConfig", "Sub_Motion_ConditionConfigDescription", "ConditionConfig")
                ]),
            new MenuItemViewModel(
                "Menu_SystemSettings",
                "Menu_SystemSettingsDescription",
                "M2,3 H14 V5 H2 Z M2,7 H14 V9 H2 Z M2,11 H14 V13 H2 Z",
                [
                    new SubMenuItemViewModel("Sub_System_UserManagement", "Sub_System_UserManagementDescription", "UserManagement"),
                    new SubMenuItemViewModel("Sub_System_PathManagement", "Sub_System_PathManagementDescription", "PathManagement"),
                    new SubMenuItemViewModel("Sub_System_LogManagement", "Sub_System_LogManagementDescription", "LogManagement"),
                    new SubMenuItemViewModel("Sub_System_PermissionManagement", "Sub_System_PermissionManagementDescription", "PermissionManagement")
                ])
        ];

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

    public void Dispose()
    {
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
            var pages = menu.SubMenuItems.Where(page => CanAccess(page.PageKey)).ToList();
            if (pages.Count > 0) MenuItems.Add(new MenuItemViewModel(menu.TitleKey, menu.DescriptionKey, menu.IconData, pages));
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
        foreach (var menuItem in MenuItems)
        {
            menuItem.RefreshLocalization();
        }

        OnPropertyChanged(nameof(SelectedMenuItem));
        OnPropertyChanged(nameof(SelectedSubMenuItem));
    }

    #endregion
}
