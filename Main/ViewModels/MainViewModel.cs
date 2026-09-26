using System.Windows.Input;
using System.Windows.Threading;
using Language.Services;
using Main.Services;

namespace Main.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherTimer _clockTimer;
    private MenuItemViewModel _selectedMenuItem;

    public MainViewModel(string username, IUserService userService)
    {
        Username = string.IsNullOrWhiteSpace(username) ? "operator" : username.Trim();
        WelcomeMessage = $"欢迎回来，{Username}";
        UserManagement = new UserManagementViewModel(userService, Username);
        ReloginCommand = new RelayCommand(_ => ReloginRequested?.Invoke(this, EventArgs.Empty));

        MenuItems =
        [
            new MenuItemViewModel(
                "Menu_Overview",
                "Menu_OverviewDescription",
                "M3,3 H15 V15 H3 Z M5,5 H13 V7 H5 Z M5,9 H9 V13 H5 Z M11,9 H13 V13 H11 Z"),
            new MenuItemViewModel(
                "Menu_Equipment",
                "Menu_EquipmentDescription",
                "M2,4 H14 V14 H2 Z M4,6 H12 V12 H4 Z M7,2 H9 V4 H7 Z"),
            new MenuItemViewModel(
                "Menu_UserManagement",
                "Menu_UserManagementDescription",
                "M8,2 A3,3 0 1 0 8,8 A3,3 0 1 0 8,2 M2,14 C2,10.5 4.7,9 8,9 C11.3,9 14,10.5 14,14 Z"),
            new MenuItemViewModel(
                "Menu_Alarms",
                "Menu_AlarmsDescription",
                "M8,2 L14,13 H2 Z M7,6 H9 V10 H7 Z M7,11 H9 V13 H7 Z"),
            new MenuItemViewModel(
                "Menu_Settings",
                "Menu_SettingsDescription",
                "M2,3 H14 V5 H2 Z M2,7 H14 V9 H2 Z M2,11 H14 V13 H2 Z")
        ];
        _selectedMenuItem = MenuItems[0];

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
        set => SetProperty(ref _selectedMenuItem, value);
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
    }
}
