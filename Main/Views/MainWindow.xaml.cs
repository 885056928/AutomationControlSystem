using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Common.Services;
using Common.Logging;
using BasicConfig.Services;
using Main.ViewModels;
using BasicConfig.Views;
using RecipeConfig.Services;
using Windows.Views;
using WpfControlLibrary.Services;
using Language.Services;

namespace Main.Views;

public partial class MainWindow : Window
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private readonly IUserService _userService;
    private readonly RecipeConfigService _recipeConfigService;
    private readonly BasicConfigService _basicConfigService;
    private readonly ILogService _logService;
    private readonly AppConfigService _appConfigService;
    private bool _shutdownComplete;
    private bool _shutdownInProgress;
    private bool _reloginAfterShutdown;
    private HwndSource? _windowSource;

    public MainWindow(IUserService userService, RecipeConfigService recipeConfigService, BasicConfigService basicConfigService, ILogService logService, AppConfigService appConfigService)
    {
        _userService = userService;
        _recipeConfigService = recipeConfigService;
        _basicConfigService = basicConfigService;
        _logService = logService;
        _appConfigService = appConfigService;
        InitializeComponent();
        Closing += OnClosingRequested;
        ContentRendered += OnFirstContentRendered;
        StateChanged += OnWindowStateChanged;
        SourceInitialized += OnSourceInitialized;
        DataContextChanged += OnDataContextChanged;
        _userService.AccessChanged += OnAccessChanged;
    }

    private async void OnFirstContentRendered(object? sender, EventArgs args)
    {
        ContentRendered -= OnFirstContentRendered;
        if (_shutdownInProgress || DataContext is not MainViewModel viewModel) return;
        try
        {
            await viewModel.InitializeMotionAsync();
        }
        catch (Exception error)
        {
            _logService.Alarm("主界面初始化异常", "MotionStartup", exception: error);
        }
    }

    private void OnAccessChanged(object? sender, EventArgs args)
    {
        foreach (Window window in OwnedWindows.Cast<Window>().ToList())
        {
            if (window is DeviceParametersWindow && !_userService.HasPermission("DeviceParametersView") ||
                window is RecipeConfig.Views.RecipeParametersWindow && !_userService.HasPermission("RecipeParametersView"))
                window.Close();
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.OldValue is MainViewModel oldViewModel)
        {
            oldViewModel.ReloginRequested -= OnReloginRequested;
        }

        if (eventArgs.NewValue is MainViewModel newViewModel)
        {
            newViewModel.RefreshTraceabilityNumbers(_basicConfigService);
            newViewModel.ReloginRequested += OnReloginRequested;
        }
    }

    private void OnReloginRequested(object? sender, EventArgs eventArgs)
    {
        if (_shutdownInProgress) return;
        _reloginAfterShutdown = true;
        Close();
    }

    private async void OnClosingRequested(object? sender, System.ComponentModel.CancelEventArgs args)
    {
        if (args.Cancel || _shutdownComplete) return;
        args.Cancel = true;
        if (_shutdownInProgress) return;
        _shutdownInProgress = true;
        // 离开检查通过后冻结编辑，避免清理等待期间新增草稿绕过第二次关闭保护。
        IsEnabled = false;
        try
        {
            // 关闭事件先暂缓退出，等待活动命令与控制卡资源释放，避免 UI 退出截断清理。
            if (DataContext is MainViewModel vm) await vm.ShutdownMotionAsync();
        }
        catch (Exception exception)
        {
            _logService.Alarm("关闭模块或运控资源失败", "MainWindow", exception: exception);
            if (DataContext is MainViewModel viewModel && !viewModel.AreModulesReleased)
            {
                _shutdownInProgress = false;
                IsEnabled = true;
                MessageDialogService.ShowError(LanguageManager.GetString("Main_ShutdownRetry") + exception.Message, owner: this);
                return;
            }
        }
        // 模块未退出时保留窗口；底层运控释放异常沿用既有记录后退出的处理，避免被已失败的会话任务困住。
        _shutdownComplete = true;
        if (_reloginAfterShutdown)
        {
            _userService.SignOut();
            _logService.SetCurrentUser("SYSTEM");
            var loginView = new LoginView(_userService, _recipeConfigService, _basicConfigService, _logService, _appConfigService);
            Application.Current.MainWindow = loginView;
            loginView.Show();
        }
        // 在首次 Closing 事件返回后重新关闭，防止同步完成的清理造成重入。
        _ = Dispatcher.BeginInvoke(new Action(Close));
    }

    private void OnOpenDeviceParametersClick(object sender, RoutedEventArgs eventArgs) => OpenDeviceParameters();

    private void OnOpenWaferSettingsClick(object sender, RoutedEventArgs eventArgs) => OpenDeviceParameters("WaferNumber");

    private void OnOpenTapeSettingsClick(object sender, RoutedEventArgs eventArgs) => OpenDeviceParameters("TapeNumber");

    private void OpenDeviceParameters(string? initialParameterKey = null)
    {
        if (!_userService.HasPermission("DeviceParametersView")) return;
        LogWindowAction("打开设备参数窗口");
        var window = new DeviceParametersWindow(_basicConfigService, _userService, initialParameterKey)
        {
            Owner = this
        };
        window.ShowDialog();
        if (window.IsSaved && DataContext is MainViewModel viewModel)
            viewModel.RefreshTraceabilityNumbers(_basicConfigService);
    }

    private void OnOpenBatchManagementClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!_userService.HasPermission("DeviceParametersView")) return;
        LogWindowAction("打开批次管理窗口");
        var window = new BatchManagementWindow(_basicConfigService, _userService) { Owner = this };
        window.ShowDialog();
        if (window.IsSaved && DataContext is MainViewModel viewModel)
            viewModel.RefreshTraceabilityNumbers(_basicConfigService);
    }

    private void OnOpenRecipeParametersClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!_userService.HasPermission("RecipeParametersView")) return;
        LogWindowAction("打开配方参数窗口");
        var window = new RecipeConfig.Views.RecipeParametersWindow(_recipeConfigService, _userService)
        {
            Owner = this
        };
        window.ShowDialog();
        if (window.IsSaved && DataContext is MainViewModel viewModel)
            viewModel.RefreshCurrentRecipeName(_recipeConfigService);
    }
    private void OnMinimizeClick(object sender, RoutedEventArgs eventArgs)
    {
        LogWindowAction("窗口最小化");
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeClick(object sender, RoutedEventArgs eventArgs)
    {
        LogWindowAction("窗口最大化/还原");
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs eventArgs)
    {
        Close();
    }

    private void LogWindowAction(string action)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.LogWindowAction(action);
        }
    }

    private void OnWindowStateChanged(object? sender, EventArgs eventArgs)
    {
        var maximized = WindowState == WindowState.Maximized;
        MaximizeIcon.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreIcon.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSourceInitialized(object? sender, EventArgs eventArgs)
    {
        var handle = new WindowInteropHelper(this).Handle;
        _windowSource = HwndSource.FromHwnd(handle);
        _windowSource?.AddHook(WindowMessageHook);
    }

    private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmGetMinMaxInfo)
        {
            ApplyWorkAreaMaximizedBounds(hwnd, lParam);
            handled = true;
        }

        return IntPtr.Zero;
    }

    private static void ApplyWorkAreaMaximizedBounds(IntPtr hwnd, IntPtr lParam)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return;
        }

        var monitorInfo = new MonitorInfo
        {
            Size = Marshal.SizeOf<MonitorInfo>()
        };

        if (!GetMonitorInfo(monitor, ref monitorInfo))
        {
            return;
        }

        var minMaxInfo = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        minMaxInfo.MaxPosition.X = monitorInfo.WorkArea.Left - monitorInfo.MonitorArea.Left;
        minMaxInfo.MaxPosition.Y = monitorInfo.WorkArea.Top - monitorInfo.MonitorArea.Top;
        minMaxInfo.MaxSize.X = monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left;
        minMaxInfo.MaxSize.Y = monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top;
        Marshal.StructureToPtr(minMaxInfo, lParam, true);
    }

    protected override void OnClosed(EventArgs eventArgs)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.ReloginRequested -= OnReloginRequested;
            viewModel.Dispose();
        }

        Closing -= OnClosingRequested;
        ContentRendered -= OnFirstContentRendered;
        DataContextChanged -= OnDataContextChanged;
        _userService.AccessChanged -= OnAccessChanged;

        _windowSource?.RemoveHook(WindowMessageHook);
        StateChanged -= OnWindowStateChanged;
        SourceInitialized -= OnSourceInitialized;
        base.OnClosed(eventArgs);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs eventArgs)
    {
        if (!_shutdownComplete && DataContext is MainViewModel viewModel && !viewModel.CanLeaveSession()) eventArgs.Cancel = true;
        base.OnClosing(eventArgs);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo monitorInfo);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect MonitorArea;
        public NativeRect WorkArea;
        public uint Flags;
    }
}
