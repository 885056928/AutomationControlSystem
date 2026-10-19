using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>系统页仅管理控制器连接与断开；日志、任务跟踪和会话生命周期由主窗口统一负责。</summary>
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
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
    public bool IsControllerConnected => _session.IsControllerConnected;
    #endregion

    #region 命令
    public AsyncRelayCommand ConnectLocalCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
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

    /// <summary>通过统一入口跟踪断开操作，并将实际返回与异常记录到主窗口日志。</summary>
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

    /// <summary>由主窗口同步状态与命令可用性，切换页面不创建或重连控制器。</summary>
    internal void RefreshState()
    {
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsControllerConnected));
        ConnectLocalCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
    }
    #endregion
}
