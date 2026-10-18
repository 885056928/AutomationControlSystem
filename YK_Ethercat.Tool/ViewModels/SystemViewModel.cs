using System.Globalization;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

/// <summary>系统页视图模型：管理连接操作、版本查询与参数；会话及任务生命周期由主窗口统一拥有。</summary>
public sealed class SystemViewModel : ObservableObject
{
    internal SystemViewModel(MainWindowViewModel owner, YkDiagnosticSession session)
    {
        _owner = owner; _session = session;
        ConnectLocalCommand = new AsyncRelayCommand(
            ExecuteConnectLocalController,
            CanConnectController,
            _owner.ReportError);
        ConnectRemoteCommand = new AsyncRelayCommand(
            ExecuteConnectRemoteController,
            CanConnectController,
            _owner.ReportError);
        DisconnectCommand = new AsyncRelayCommand(
            ExecuteDisconnectController,
            CanDisconnectController,
            _owner.ReportError);
        OpenRuntimeChannelCommand = new AsyncRelayCommand(
            ExecuteOpenRuntimeChannel,
            CanOpenRuntimeChannel,
            _owner.ReportError);
        ReleaseSystemResourcesCommand = new AsyncRelayCommand(
            ExecuteReleaseSystemResources,
            CanReleaseSystemResources,
            _owner.ReportError);
        GetLibraryVersionCommand = new AsyncRelayCommand(
            ExecuteGetLibraryVersion,
            CanGetLibraryVersion,
            _owner.ReportError);
        GetRuntimeVersionCommand = new AsyncRelayCommand(
            ExecuteGetRuntimeVersion,
            CanQueryRuntime,
            _owner.ReportError);
        GetThreadIdCommand = new AsyncRelayCommand(
            ExecuteGetThreadId,
            CanQueryRuntime,
            _owner.ReportError);
    }

    #region 属性
    private readonly MainWindowViewModel _owner;
    private readonly YkDiagnosticSession _session;
    private string _address = "192.168.0.10", _port = "50001";
    private string _libraryVersion = "--", _runtimeVersion = "--", _threadId = "--";
    public bool IsEditable => _owner.IsEditable;
    public bool IsConnected => _session.IsConnected;
    public bool IsControllerConnected => _session.IsControllerConnected;
    public string ControllerState => IsControllerConnected ? "已连接" : "未连接";
    public string RuntimeChannelState => IsConnected ? "已打开" : "未打开";
    public string Address { get => _address; set => SetProperty(ref _address, value); }
    public string Port { get => _port; set => SetProperty(ref _port, value); }
    public string LibraryVersion { get => _libraryVersion; private set => SetProperty(ref _libraryVersion, value); }
    public string RuntimeVersion { get => _runtimeVersion; private set => SetProperty(ref _runtimeVersion, value); }
    public string ThreadId { get => _threadId; private set => SetProperty(ref _threadId, value); }
    public string ResultTitle => _owner.ResultTitle;
    public string ResultJson => _owner.ResultJson;
    #endregion

    #region 命令
    public AsyncRelayCommand ConnectLocalCommand { get; }
    public AsyncRelayCommand ConnectRemoteCommand { get; }
    public AsyncRelayCommand DisconnectCommand { get; }
    public AsyncRelayCommand OpenRuntimeChannelCommand { get; }
    public AsyncRelayCommand ReleaseSystemResourcesCommand { get; }
    public AsyncRelayCommand GetLibraryVersionCommand { get; }
    public AsyncRelayCommand GetRuntimeVersionCommand { get; }
    public AsyncRelayCommand GetThreadIdCommand { get; }
    #endregion

    #region 方法
    private Task ExecuteConnectLocalController(object? parameter)
    {
        return _owner.RunAsync(
            "连接本机控制器",
            AttachLocalController,
            completed: ClearRuntimeResultsAfterConnectionChange);
    }

    private bool CanConnectController(object? parameter)
    {
        return IsEditable && !IsControllerConnected;
    }

    private string AttachLocalController()
    {
        _session.AttachLocalController();
        return "已选择本机控制器，请打开 Runtime 通讯通道。";
    }

    private Task ExecuteConnectRemoteController(object? parameter)
    {
        var address = Address;
        if (!uint.TryParse(Port, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is 0 or > 65535)
            throw new ArgumentException("端口须为 1～65535 的整数。");

        // 保留本次请求的地址与端口快照，后台操作不读取可能随后变更的输入框。
        return _owner.RunAsync(
            $"远程连接 {address}:{port}",
            () => ConnectRemoteController(address, port),
            completed: ClearRuntimeResultsAfterConnectionChange);
    }

    private string ConnectRemoteController(string address, uint port)
    {
        _session.ConnectController(address, port);
        return "远程控制器已连接，请打开 Runtime 通讯通道。";
    }

    private Task ExecuteDisconnectController(object? parameter)
    {
        return _owner.RunAsync(
            "断开控制器",
            DisconnectController,
            completed: ClearRuntimeResultsAfterConnectionChange);
    }

    private bool CanDisconnectController(object? parameter)
    {
        // 释放失败时仍允许再次断开，以回收 SDK 保留的句柄。
        return IsEditable;
    }

    private string DisconnectController()
    {
        _session.Disconnect();
        return "控制器已断开，系统资源已释放。";
    }

    private Task ExecuteOpenRuntimeChannel(object? parameter)
    {
        return _owner.RunAsync(
            "打开 Runtime 通讯通道",
            OpenRuntimeChannel);
    }

    private bool CanOpenRuntimeChannel(object? parameter)
    {
        return IsEditable && IsControllerConnected && !IsConnected;
    }

    private string OpenRuntimeChannel()
    {
        _session.OpenRuntimeChannel();
        return "和 Runtime(ProR) 的通讯通道已打开。";
    }

    private Task ExecuteReleaseSystemResources(object? parameter)
    {
        return _owner.RunAsync(
            "释放系统资源",
            ReleaseSystemResources,
            completed: ClearRuntimeResultsAfterConnectionChange);
    }

    private bool CanReleaseSystemResources(object? parameter)
    {
        return IsEditable && IsConnected;
    }

    private string ReleaseSystemResources()
    {
        _session.CloseRuntimeChannel();
        return "系统资源已释放，控制器连接保留。";
    }

    private void ClearRuntimeResultsAfterConnectionChange(string result)
    {
        ClearRuntimeResults();
    }

    private Task ExecuteGetLibraryVersion(object? parameter)
    {
        return _owner.RunAsync(
            "System.GetSysVersion",
            ReadLibraryVersion,
            completed: UpdateLibraryVersion);
    }

    private bool CanGetLibraryVersion(object? parameter)
    {
        return IsEditable;
    }

    private string ReadLibraryVersion()
    {
        return _session.Execute("System.GetSysVersion", "{}");
    }

    private void UpdateLibraryVersion(string result)
    {
        LibraryVersion = FormatVersion(result);
    }

    private Task ExecuteGetRuntimeVersion(object? parameter)
    {
        return _owner.RunAsync(
            "System.GetRuntimeVersion",
            ReadRuntimeVersion,
            completed: UpdateRuntimeVersion);
    }

    private bool CanQueryRuntime(object? parameter)
    {
        return IsEditable && IsConnected;
    }

    private string ReadRuntimeVersion()
    {
        return _session.Execute("System.GetRuntimeVersion", "{}");
    }

    private void UpdateRuntimeVersion(string result)
    {
        RuntimeVersion = FormatVersion(result);
    }

    private Task ExecuteGetThreadId(object? parameter)
    {
        return _owner.RunAsync(
            "System.GetThreadID",
            ReadThreadId,
            completed: UpdateThreadId);
    }

    private string ReadThreadId()
    {
        return _session.Execute("System.GetThreadID", "{}");
    }

    private void UpdateThreadId(string result)
    {
        ThreadId = result;
    }

    /// <summary>由主窗口在公共操作状态变化后同步通知，避免切页时重复订阅或创建控制器连接。</summary>
    internal void RefreshState()
    {
        if (!IsConnected) ClearRuntimeResults();
        foreach (var name in new[] { nameof(IsEditable), nameof(IsConnected), nameof(IsControllerConnected), nameof(ControllerState), nameof(RuntimeChannelState), nameof(ResultTitle), nameof(ResultJson) }) OnPropertyChanged(name);
        foreach (var command in new[] { ConnectLocalCommand, ConnectRemoteCommand, DisconnectCommand, OpenRuntimeChannelCommand, ReleaseSystemResourcesCommand, GetLibraryVersionCommand, GetRuntimeVersionCommand, GetThreadIdCommand }) command.RaiseCanExecuteChanged();
    }
    private static string FormatVersion(string json)
    {
        // SDK 未公开版本位段格式，同时展示原始十进制及十六进制值，避免猜测版本号。
        var value = System.Text.Json.JsonSerializer.Deserialize<uint>(json);
        return $"{value} (0x{value:X8})";
    }
    private void ClearRuntimeResults()
    {
        RuntimeVersion = "--"; ThreadId = "--";
    }
    #endregion
}
