using Pages.ViewModels;
using Common.Mvvm;
using System.Windows.Input;
using System.Windows.Threading;
using Language.Services;
using Common.Services;

namespace Windows.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _clockTimer;
    private MenuItemViewModel _selectedMenuItem;
    private SubMenuItemViewModel? _selectedSubMenuItem;

    public MainViewModel(string username, IUserService userService)
    {
        Username = string.IsNullOrWhiteSpace(username) ? "operator" : username.Trim();
        WelcomeMessage = $"欢迎回来，{Username}";
        UserManagement = new UserManagementViewModel(userService, Username);
        ReloginCommand = new RelayCommand(_ => ReloginRequested?.Invoke(this, EventArgs.Empty));

        MenuItems =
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
                    new SubMenuItemViewModel("Sub_System_UserManagement", "Sub_System_UserManagementDescription", "UserManagement")
                ])
        ];

        _selectedMenuItem = MenuItems[0];
        _selectedSubMenuItem = _selectedMenuItem.SubMenuItems[0];

        _clockTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += OnClockTick;
        _clockTimer.Start();
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    public event EventHandler? ReloginRequested;

    public string Username { get; }

    public string WelcomeMessage { get; }

    public string CurrentTime => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    public IReadOnlyList<MenuItemViewModel> MenuItems { get; }

    public UserManagementViewModel UserManagement { get; }

    public ICommand ReloginCommand { get; }

    public MenuItemViewModel SelectedMenuItem
    {
        get => _selectedMenuItem;
        set
        {
            if (SetProperty(ref _selectedMenuItem, value))
            {
                SelectedSubMenuItem = value?.SubMenuItems.FirstOrDefault();
            }
        }
    }

    public SubMenuItemViewModel? SelectedSubMenuItem
    {
        get => _selectedSubMenuItem;
        set
        {
            if (SetProperty(ref _selectedSubMenuItem, value))
            {
                OnPropertyChanged(nameof(SelectedMenuItem));
            }
        }
    }

    public void Dispose()
    {
        _clockTimer.Stop();
        _clockTimer.Tick -= OnClockTick;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
        UserManagement.Dispose();
    }

    private void OnClockTick(object? sender, EventArgs eventArgs)
    {
        OnPropertyChanged(nameof(CurrentTime));
    }

    private void OnLanguageChanged(object? sender, EventArgs eventArgs)
    {
        foreach (var menuItem in MenuItems)
        {
            menuItem.RefreshLocalization();
        }

        OnPropertyChanged(nameof(SelectedMenuItem));
        OnPropertyChanged(nameof(SelectedSubMenuItem));
    }
}
