using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>系统页管理控制器连接、断开与冷/热复位；状态反馈、任务跟踪和会话生命周期由主窗口统一负责。</summary>
public sealed class SystemViewModel : ObservableObject
{
    internal SystemViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner;
        _session = session;
        ConnectLocalCommand = new AsyncRelayCommand(
            ExecuteConnectLocalController,
            CanConnectLocalController,
            _owner.ReportError);
        DisconnectCommand = new AsyncRelayCommand(
            ExecuteDisconnectController,
            CanDisconnectController,
            _owner.ReportError);
        ColdResetCommand = new AsyncRelayCommand(
            ExecuteColdReset,
            CanColdReset,
            _owner.ReportError);
        WarmResetCommand = new AsyncRelayCommand(
            ExecuteWarmReset,
            CanWarmReset,
            _owner.ReportError);
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
    public bool IsControllerConnected => _session.IsControllerConnected;
    public bool IsConfirmationPending => _owner.IsConfirmationPending;
    private string _resetConfirmationMessage = "是否执行复位？";
    public string ResetConfirmationMessage
    {
        get => _resetConfirmationMessage;
        private set => SetProperty(ref _resetConfirmationMessage, value);
    }
    #endregion

    #region 命令
    public AsyncRelayCommand ConfirmCommand => _owner.ConfirmCommand;
    public RelayCommand CancelCommand => _owner.CancelCommand;
    public AsyncRelayCommand ConnectLocalCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand ColdResetCommand { get; }
    public AsyncRelayCommand WarmResetCommand { get; }
    #endregion

    #region 方法
    /// <summary>沿用共享任务入口跟踪连接，避免忙碌或退出期间重复下发。</summary>
    private Task ExecuteConnectLocalController(object? parameter)
    {
        return _owner.RunAsync(
            "连接控制器",
            ConnectLocalController);
    }

    /// <summary>已建立连接或尚有待回收句柄时，需先断开再连接。</summary>
    private bool CanConnectLocalController(object? parameter)
    {
        return IsEditable && !IsControllerConnected && !IsConnected;
    }

    /// <summary>一次完成本机控制器与 Runtime 连接，避免删除通道按钮后无法执行设备指令。</summary>
    private string ConnectLocalController()
    {
        _session.ConnectLocal();
        return "控制器已连接。";
    }

    /// <summary>通过统一入口跟踪断开操作，并将实际返回与异常显示在底栏。</summary>
    private Task ExecuteDisconnectController(object? parameter)
    {
        return _owner.RunAsync(
            "断开控制器",
            DisconnectController);
    }

    /// <summary>释放失败时仍允许再次断开，以回收 SDK 保留的句柄。</summary>
    private bool CanDisconnectController(object? parameter)
    {
        return IsEditable;
    }

    /// <summary>由硬件管控停止并确认归属运动后释放连接；失败保留资源供重试。</summary>
    private string DisconnectController()
    {
        _session.Disconnect();
        return "控制器已断开，系统资源已释放。";
    }

    /// <summary>采用厂商示例的 1000ms 重启间隔，交给共享确认入口，点击时不直接复位。</summary>
    private Task ExecuteColdReset(object? parameter)
    {
        ResetConfirmationMessage = "是否执行冷复位？";
        return _owner.RequestDiagnosticCommand("System.SysColdReset", "{\"delay\":1000}", operationTitle: "冷复位");
    }

    /// <summary>连接可用且控制器目录支持冷复位时允许创建请求。</summary>
    private bool CanColdReset(object? parameter)
    {
        return IsEditable && IsConnected && _session.Commands.Any(command => command.Key == "System.SysColdReset");
    }

    /// <summary>默认复位主站 A，厂商定义同时复位其他节点；弹窗仅显示操作名称，参数仍固定在请求中。</summary>
    private Task ExecuteWarmReset(object? parameter)
    {
        ResetConfirmationMessage = "是否执行热复位？";
        return _owner.RequestDiagnosticCommand("System.SysWarmReset", "{\"master\":\"YKE_ECAT_A\"}", operationTitle: "热复位");
    }

    /// <summary>连接可用且控制器目录支持热复位时允许创建请求。</summary>
    private bool CanWarmReset(object? parameter)
    {
        return IsEditable && IsConnected && _session.Commands.Any(command => command.Key == "System.SysWarmReset");
    }

    /// <summary>由主窗口同步状态与命令可用性，切换页面不创建或重连控制器。</summary>
    internal void RefreshState()
    {
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsControllerConnected));
        ConnectLocalCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
        ColdResetCommand.RaiseCanExecuteChanged();
        WarmResetCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(IsConfirmationPending));
    }
    #endregion
}
