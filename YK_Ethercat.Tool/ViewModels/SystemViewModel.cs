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
    /// <summary>通过主窗口跟踪本机控制器选择任务，成功后清除上次 Runtime 查询结果。</summary>
    private Task ExecuteConnectLocalController(object? parameter)
    {
        return _owner.RunAsync(
            "连接本机控制器",
            AttachLocalController,
            completed: ClearRuntimeResultsAfterConnectionChange);
    }

    /// <summary>仅在页面可编辑且尚未选择控制器时允许发起连接。</summary>
    private bool CanConnectController(object? parameter)
    {
        return IsEditable && !IsControllerConnected;
    }

    /// <summary>选择本机控制器；Runtime 通讯通道仍需单独打开。</summary>
    private string AttachLocalController()
    {
        _session.AttachLocalController();
        return "已选择本机控制器，请打开 Runtime 通讯通道。";
    }

    /// <summary>校验远程端口并固定地址与端口，连接成功后清除旧查询结果。</summary>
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

    /// <summary>使用本次请求的地址和端口连接远程控制器，保留单独打开通道的操作步骤。</summary>
    private string ConnectRemoteController(string address, uint port)
    {
        _session.ConnectController(address, port);
        return "远程控制器已连接，请打开 Runtime 通讯通道。";
    }

    /// <summary>通过共享任务入口断开控制器，成功后清除失效的 Runtime 查询结果。</summary>
    private Task ExecuteDisconnectController(object? parameter)
    {
        return _owner.RunAsync(
            "断开控制器",
            DisconnectController,
            completed: ClearRuntimeResultsAfterConnectionChange);
    }

    /// <summary>页面可编辑时允许断开，包括资源释放失败后再次尝试回收句柄。</summary>
    private bool CanDisconnectController(object? parameter)
    {
        // 释放失败时仍允许再次断开，以回收 SDK 保留的句柄。
        return IsEditable;
    }

    /// <summary>断开控制器并释放其系统资源，返回供统一结果与日志显示的说明。</summary>
    private string DisconnectController()
    {
        _session.Disconnect();
        return "控制器已断开，系统资源已释放。";
    }

    /// <summary>通过主窗口执行并跟踪 Runtime 通道打开操作。</summary>
    private Task ExecuteOpenRuntimeChannel(object? parameter)
    {
        return _owner.RunAsync(
            "打开 Runtime 通讯通道",
            OpenRuntimeChannel);
    }

    /// <summary>仅在控制器已连接、通道未打开且页面可编辑时允许打开通道。</summary>
    private bool CanOpenRuntimeChannel(object? parameter)
    {
        return IsEditable && IsControllerConnected && !IsConnected;
    }

    /// <summary>打开当前控制器与 Runtime 的通讯通道，并返回操作说明。</summary>
    private string OpenRuntimeChannel()
    {
        _session.OpenRuntimeChannel();
        return "和 Runtime(ProR) 的通讯通道已打开。";
    }

    /// <summary>执行 Runtime 资源释放，成功后清除通道相关查询结果。</summary>
    private Task ExecuteReleaseSystemResources(object? parameter)
    {
        return _owner.RunAsync(
            "释放系统资源",
            ReleaseSystemResources,
            completed: ClearRuntimeResultsAfterConnectionChange);
    }

    /// <summary>仅在页面可编辑且 Runtime 通道已打开时允许释放其资源。</summary>
    private bool CanReleaseSystemResources(object? parameter)
    {
        return IsEditable && IsConnected;
    }

    /// <summary>关闭 Runtime 通道并释放资源，同时保留控制器连接。</summary>
    private string ReleaseSystemResources()
    {
        _session.CloseRuntimeChannel();
        return "系统资源已释放，控制器连接保留。";
    }

    /// <summary>连接或资源操作成功后清除旧结果，避免继续展示上一通道的数据。</summary>
    private void ClearRuntimeResultsAfterConnectionChange(string result)
    {
        ClearRuntimeResults();
    }

    /// <summary>查询 SDK 库版本，并在任务完成后更新版本显示。</summary>
    private Task ExecuteGetLibraryVersion(object? parameter)
    {
        return _owner.RunAsync(
            "System.GetSysVersion",
            ReadLibraryVersion,
            completed: UpdateLibraryVersion);
    }

    /// <summary>页面可编辑时即可查询本机库版本，无须先打开 Runtime 通道。</summary>
    private bool CanGetLibraryVersion(object? parameter)
    {
        return IsEditable;
    }

    /// <summary>执行 SDK 库版本查询，返回原始 JSON 结果供统一日志与显示使用。</summary>
    private string ReadLibraryVersion()
    {
        return _session.Execute("System.GetSysVersion", "{}");
    }

    /// <summary>将库版本原始结果转换为四段十进制版本号。</summary>
    private void UpdateLibraryVersion(string result)
    {
        LibraryVersion = FormatVersion(result);
    }

    /// <summary>通过共享任务入口查询 Runtime 版本，并更新当前页面结果。</summary>
    private Task ExecuteGetRuntimeVersion(object? parameter)
    {
        return _owner.RunAsync(
            "System.GetRuntimeVersion",
            ReadRuntimeVersion,
            completed: UpdateRuntimeVersion);
    }

    /// <summary>仅在页面可编辑且 Runtime 通道已打开时允许查询运行时信息。</summary>
    private bool CanQueryRuntime(object? parameter)
    {
        return IsEditable && IsConnected;
    }

    /// <summary>查询当前 Runtime 的版本，保留原始 JSON 返回值。</summary>
    private string ReadRuntimeVersion()
    {
        return _session.Execute("System.GetRuntimeVersion", "{}");
    }

    /// <summary>将 Runtime 版本结果转换为与库版本一致的显示格式。</summary>
    private void UpdateRuntimeVersion(string result)
    {
        RuntimeVersion = FormatVersion(result);
    }

    /// <summary>查询 Runtime 线程标识，并在任务完成后更新显示。</summary>
    private Task ExecuteGetThreadId(object? parameter)
    {
        return _owner.RunAsync(
            "System.GetThreadID",
            ReadThreadId,
            completed: UpdateThreadId);
    }

    /// <summary>执行 Runtime 线程标识查询，返回 SDK 序列化后的原始结果。</summary>
    private string ReadThreadId()
    {
        return _session.Execute("System.GetThreadID", "{}");
    }

    /// <summary>将本次查询返回的线程标识同步到系统页显示。</summary>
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
    /// <summary>按十进制版本编码生成四段显示值，保留各段中的零。</summary>
    private static string FormatVersion(string json)
    {
        var value = System.Text.Json.JsonSerializer.Deserialize<uint>(json);
        // SDK 的版本按十进制位编码，例如 1533 对应 V1.5.3.3，不按字节或十六进制拆分。
        return string.Format(
            CultureInfo.InvariantCulture,
            "V{0}.{1}.{2}.{3}",
            value / 1000,
            value / 100 % 10,
            value / 10 % 10,
            value % 10);
    }
    /// <summary>将依赖 Runtime 通道的查询值恢复为占位符，库版本显示继续保留。</summary>
    private void ClearRuntimeResults()
    {
        RuntimeVersion = "--"; ThreadId = "--";
    }
    #endregion
}
