using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Controllers;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

public sealed record DiagnosticGroup(string Id, string Title, string PageTemplateKey = "CommandPage");

/// <summary>主窗口专属视图模型：管理菜单、控制器会话与统一日志，固定请求并在退出时等待真实调用结束。</summary>
public sealed class MainWindowViewModel : ObservableObject
{
    #region 属性
    private readonly YkDiagnosticSession _session;
    private readonly HashSet<Task> _active = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ObservableCollection<string> _logs = [];
    private Task? _shutdown;
    private bool _closing;
    private int _busy;
    private DiagnosticGroup _selectedGroup;
    private DiagnosticGroup _selectedMenu;
    private bool _filteringCommands;
    private YkDiagnosticCommand? _selectedCommand;
    private (YkDiagnosticCommand Command, string Json)? _pending;
    private string _search = "", _parameters = "{}", _result = "", _resultTitle = "尚未执行指令";
    private string _status = "请先连接控制器，再打开 Runtime 通讯通道。";
    private string _libraryVersion = "--", _runtimeVersion = "--", _threadId = "--";
    public IReadOnlyList<DiagnosticGroup> Groups { get; } = [new("Axis", "轴指令"), new("Io", "IO 指令"), new("System", "系统指令"), new("Pdo", "PDO 指令"), new("Sdo", "SDO 指令")];
    public IReadOnlyList<DiagnosticGroup> Menus { get; }
    public DiagnosticGroup SelectedMenu
    {
        get => _selectedMenu;
        set
        {
            if (!IsEditable || !Menus.Contains(value) || !SetProperty(ref _selectedMenu, value)) return;
            // 仅指令分类菜单改变筛选，其他页面通过各自模板进入同一容器。
            if (Groups.FirstOrDefault(group => group.Id == value.Id) is { } group) SelectedGroup = group;
            OnPropertyChanged(nameof(CurrentPage));
        }
    }
    public DiagnosticGroup CurrentPage => SelectedMenu;
    public IReadOnlyList<YkDiagnosticCommand> Commands => _session.Commands;
    public ObservableCollection<YkDiagnosticCommand> VisibleCommands { get; } = [];
    public ReadOnlyObservableCollection<string> Logs { get; }
    public bool IsConnected => _session.IsConnected;
    public bool IsControllerConnected => _session.IsControllerConnected;
    public bool IsBusy => _busy > 0;
    public bool IsClosing => _closing;
    public bool IsConfirmationPending => _pending.HasValue;
    public bool IsEditable => !IsBusy && !_closing && !IsConfirmationPending;
    public string ConnectionText => IsConnected ? "Runtime 通道已打开" : IsControllerConnected ? "控制器已连接 · 通道未打开" : "控制器未连接";
    public string ControllerState => IsControllerConnected ? "已连接" : "未连接";
    public string RuntimeChannelState => IsConnected ? "已打开" : "未打开";
    public string LibraryVersion { get => _libraryVersion; private set => SetProperty(ref _libraryVersion, value); }
    public string RuntimeVersion { get => _runtimeVersion; private set => SetProperty(ref _runtimeVersion, value); }
    public string ThreadId { get => _threadId; private set => SetProperty(ref _threadId, value); }
    public string CurrentTime => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    public string Version => "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");
    public string CommandCount => $"{VisibleCommands.Count} / {Commands.Count} 条指令";
    public bool CanExportLogs => _logs.Count > 0 && !_closing;
    public string LogText => string.Join(Environment.NewLine, _logs);
    public string Address { get; set; } = "192.168.0.10";
    public string Port { get; set; } = "50001";
    public string StopAxisIndex { get; set; } = "0";
    public string StatusMessage { get => _status; private set => SetProperty(ref _status, value); }
    public string ResultJson { get => _result; private set => SetProperty(ref _result, value); }
    public string ResultTitle { get => _resultTitle; private set => SetProperty(ref _resultTitle, value); }
    public string PendingSummary => _pending is { } request ? request.Command.Key + Environment.NewLine + request.Json : "";
    public string CommandKind => SelectedCommand is null ? "未选择指令" : SelectedCommand.IsReadOnly ? "读取指令" : "设备状态变更指令";
    public DiagnosticGroup SelectedGroup
    {
        get => _selectedGroup;
        set { if (IsEditable && Groups.Contains(value) && SetProperty(ref _selectedGroup, value) && SearchText.Trim().Length == 0) FilterCommands(); }
    }
    public string SearchText
    {
        get => _search;
        set { if (IsEditable && SetProperty(ref _search, value)) FilterCommands(); }
    }
    public YkDiagnosticCommand? SelectedCommand
    {
        get => _selectedCommand;
        set
        {
            if (_filteringCommands || !IsEditable || value is not null && !Commands.Contains(value) || !SetProperty(ref _selectedCommand, value)) return;
            _parameters = value?.ParameterTemplate ?? "{}";
            OnPropertyChanged(nameof(ParameterJson)); OnPropertyChanged(nameof(CommandKind)); Notify();
        }
    }
    public string ParameterJson
    {
        get => _parameters;
        set { if (IsEditable) SetProperty(ref _parameters, value); }
    }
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
    public AsyncRelayCommand ExecuteCommand { get; }
    public AsyncRelayCommand ConfirmCommand { get; }
    public AsyncRelayCommand StopAxisCommand { get; }
    public AsyncRelayCommand ExportLogsCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand RestoreTemplateCommand { get; }
    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
    #endregion

    #region 方法
    public MainWindowViewModel(YkDiagnosticSession? session = null)
    {
        _session = session ?? new(); Logs = new(_logs); _selectedGroup = Groups[0];
        Menus = [new("Connection", "系统", "SystemPage"), .. Groups]; _selectedMenu = Menus[0];
        ConnectLocalCommand = new(_ => RunAsync("连接本机控制器", () => { _session.AttachLocalController(); return "已选择本机控制器，请打开 Runtime 通讯通道。"; }, completed: _ => ClearRuntimeResults()), _ => IsEditable && !IsControllerConnected, ReportError);
        ConnectRemoteCommand = new(_ => ConnectRemoteAsync(), _ => IsEditable && !IsControllerConnected, ReportError);
        // 释放失败时仍允许再次断开，以回收 SDK 保留的句柄。
        DisconnectCommand = new(_ => RunAsync("断开控制器", () => { _session.Disconnect(); return "控制器已断开，系统资源已释放。"; }, completed: _ => ClearRuntimeResults()), _ => IsEditable, ReportError);
        OpenRuntimeChannelCommand = new(_ => RunAsync("打开 Runtime 通讯通道", () => { _session.OpenRuntimeChannel(); return "和 Runtime(ProR) 的通讯通道已打开。"; }), _ => IsEditable && IsControllerConnected && !IsConnected, ReportError);
        ReleaseSystemResourcesCommand = new(_ => RunAsync("释放系统资源", () => { _session.CloseRuntimeChannel(); return "系统资源已释放，控制器连接保留。"; }, completed: _ => ClearRuntimeResults()), _ => IsEditable && IsConnected, ReportError);
        GetLibraryVersionCommand = new(_ => QuerySystemAsync("System.GetSysVersion", value => LibraryVersion = FormatVersion(value)), _ => IsEditable, ReportError);
        GetRuntimeVersionCommand = new(_ => QuerySystemAsync("System.GetRuntimeVersion", value => RuntimeVersion = FormatVersion(value)), _ => IsEditable && IsConnected, ReportError);
        GetThreadIdCommand = new(_ => QuerySystemAsync("System.GetThreadID", value => ThreadId = value), _ => IsEditable && IsConnected, ReportError);
        ExecuteCommand = new(_ => PrepareExecutionAsync(), _ => IsEditable && IsConnected && SelectedCommand is not null, ReportError);
        ConfirmCommand = new(_ => ConfirmAsync(), _ => IsConfirmationPending && !_closing && !IsBusy && IsConnected, ReportError);
        StopAxisCommand = new(_ => StopAsync(), _ => !_closing && IsConnected, ReportError);
        ExportLogsCommand = new(ExportAsync, path => path is string && _logs.Count > 0 && !_closing, ReportError);
        CancelCommand = new(_ => { _pending = null; StatusMessage = "已取消，未下发指令。"; Notify(); }, _ => IsConfirmationPending && !_closing);
        RestoreTemplateCommand = new(_ => ParameterJson = SelectedCommand?.ParameterTemplate ?? "{}", _ => IsEditable && SelectedCommand is not null);
        ClearSearchCommand = new(_ => SearchText = "", _ => IsEditable && SearchText.Length > 0);
        ClearLogsCommand = new(_ => { _logs.Clear(); OnPropertyChanged(nameof(LogText)); Notify(); }, _ => _logs.Count > 0 && !_closing);
        FilterCommands();
        _clock.Tick += OnClockTick; _clock.Start();
    }
    private void OnClockTick(object? sender, EventArgs args) => OnPropertyChanged(nameof(CurrentTime));
    private void FilterCommands()
    {
        var search = SearchText.Trim(); var selected = SelectedCommand;
        var filtered = Commands.Where(command => search.Length > 0
            ? command.Key.Contains(search, StringComparison.OrdinalIgnoreCase) || command.Signature.Contains(search, StringComparison.OrdinalIgnoreCase)
            : command.Group == SelectedGroup.Id).ToArray();
        // 保留仍匹配的选项，避免 ComboBox 临时移除当前项后丢失显示或回传空选择。
        _filteringCommands = true;
        try
        {
            for (var index = VisibleCommands.Count - 1; index >= 0; index--)
                if (!filtered.Contains(VisibleCommands[index])) VisibleCommands.RemoveAt(index);
            for (var index = 0; index < filtered.Length; index++)
            {
                var current = VisibleCommands.IndexOf(filtered[index]);
                if (current < 0) VisibleCommands.Insert(index, filtered[index]);
                else if (current != index) VisibleCommands.Move(current, index);
            }
        }
        finally { _filteringCommands = false; }
        if (!filtered.Contains(selected)) SelectedCommand = filtered.FirstOrDefault(command => command.IsReadOnly) ?? filtered.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedCommand));
        OnPropertyChanged(nameof(CommandCount)); ClearSearchCommand?.RaiseCanExecuteChanged();
    }
    private Task ConnectRemoteAsync()
    {
        var address = Address;
        if (!uint.TryParse(Port, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is 0 or > 65535)
            throw new ArgumentException("端口须为 1～65535 的整数。");
        return RunAsync($"远程连接 {address}:{port}", () => { _session.ConnectController(address, port); return "远程控制器已连接，请打开 Runtime 通讯通道。"; }, completed: _ => ClearRuntimeResults());
    }
    private Task QuerySystemAsync(string key, Action<string> completed) => RunAsync(key, () => _session.Execute(key, "{}"), completed: completed);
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
    private Task PrepareExecutionAsync()
    {
        var command = SelectedCommand!; var json = ParameterJson;
        command.ValidateParameters(json);
        if (command.RequiresConfirmation)
        {
            _pending = (command, json); StatusMessage = "请核对下方指令及参数，确认后下发。"; Notify();
            return Task.CompletedTask;
        }
        return RunAsync(command.Key + " " + json, () => _session.Execute(command.Key, json));
    }
    private Task ConfirmAsync()
    {
        var request = _pending!.Value; _pending = null; Notify();
        return RunAsync(request.Command.Key + " " + request.Json, () => _session.Execute(request.Command.Key, request.Json));
    }
    private Task StopAsync()
    {
        if (!uint.TryParse(StopAxisIndex, NumberStyles.None, CultureInfo.InvariantCulture, out var axis) || axis >= YkEthercatHardware.AxisCapacity)
            throw new ArgumentException("停止轴号超出控制器范围。");
        return RunAsync($"紧急停止轴 {axis}", () => { _session.StopAxis(axis); return "停止指令已发送，请读取轴状态确认。"; }, interrupt: true);
    }
    private Task RunAsync(string title, Func<string> operation, bool interrupt = false, Action<string>? completed = null)
    {
        if (_closing || !interrupt && IsBusy) return Task.CompletedTask;
        var task = RunCoreAsync(title, operation, completed); _active.Add(task);
        return TrackAsync(task);
    }
    private async Task TrackAsync(Task task) { try { await task; } finally { _active.Remove(task); } }
    private async Task RunCoreAsync(string title, Func<string> operation, Action<string>? completed)
    {
        _busy++; StatusMessage = "正在执行，请等待 SDK 返回…"; AddLog("请求 " + title); Notify();
        try
        {
            // SDK 同步调用可能阻塞，只在此执行边界进入线程池；任务始终跟踪，退出不丢弃句柄。
            var result = await Task.Run(operation);
            ResultTitle = title.Split(' ')[0]; ResultJson = result;
            completed?.Invoke(result);
            StatusMessage = "调用成功；动作完成情况请以实际回读为准。"; AddLog("返回 " + result);
        }
        catch (Exception error) { ReportError(error); }
        finally { if (!IsConnected) ClearRuntimeResults(); _busy--; Notify(); }
    }
    public void ReportError(Exception error)
    {
        StatusMessage = "操作失败：" + error.Message;
        ResultTitle = "失败详情"; ResultJson = error.ToString(); AddLog(StatusMessage);
    }
    private void AddLog(string message)
    {
        _logs.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}");
        while (_logs.Count > 500) _logs.RemoveAt(0);
        OnPropertyChanged(nameof(LogText)); Notify();
    }
    private Task ExportAsync(object? path)
    {
        var task = WriteLogsAsync((string)path!, LogText); _active.Add(task);
        return TrackAsync(task);
    }
    private async Task WriteLogsAsync(string path, string snapshot)
    {
        await File.WriteAllTextAsync(path, snapshot, new UTF8Encoding(false));
        StatusMessage = "当前窗口日志已导出。";
    }
    private void Notify()
    {
        foreach (var name in new[] { nameof(IsBusy), nameof(IsEditable), nameof(IsConnected), nameof(IsControllerConnected), nameof(ControllerState), nameof(RuntimeChannelState), nameof(IsClosing), nameof(IsConfirmationPending), nameof(PendingSummary), nameof(ConnectionText), nameof(CanExportLogs) }) OnPropertyChanged(name);
        foreach (var command in new[] { ConnectLocalCommand, ConnectRemoteCommand, DisconnectCommand, OpenRuntimeChannelCommand, ReleaseSystemResourcesCommand, GetLibraryVersionCommand, GetRuntimeVersionCommand, GetThreadIdCommand, ExecuteCommand, ConfirmCommand, StopAxisCommand, ExportLogsCommand }) command?.RaiseCanExecuteChanged();
        foreach (var command in new[] { CancelCommand, RestoreTemplateCommand, ClearSearchCommand, ClearLogsCommand }) command?.RaiseCanExecuteChanged();
    }
    public Task ShutdownAsync()
    {
        // 即使后台释放极快地失败，也不能把已失败任务永久缓存，下一次关闭仍应重试。
        if (_shutdown is { IsFaulted: true } or { IsCanceled: true }) _shutdown = null;
        return _shutdown ??= ShutdownCoreAsync();
    }
    private async Task ShutdownCoreAsync()
    {
        _closing = true; _pending = null; Notify();
        try
        {
            await Task.WhenAll(_active.ToArray());
            await Task.Run(_session.Dispose);
            _clock.Stop(); _clock.Tick -= OnClockTick;
        }
        catch
        {
            // 释放失败保留窗口和完整错误供处理，并允许用户再次关闭重试。
            _closing = false; _shutdown = null; Notify(); throw;
        }
    }
    #endregion
}
