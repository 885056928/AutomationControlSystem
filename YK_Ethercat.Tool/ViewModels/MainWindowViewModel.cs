using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

public sealed record DiagnosticGroup(string Id, string Title, string PageTemplateKey = "CommandPage");

/// <summary>主窗口专属视图模型：管理菜单、控制器会话与统一日志，固定请求并在退出时等待真实调用结束。</summary>
public sealed class MainWindowViewModel : ObservableObject
{
    public MainWindowViewModel(YkDiagnosticSession? session = null)
    {
        _session = session ?? new(); Logs = new(_logs); _selectedGroup = Groups[0];
        Menus = [new("Connection", "系统", "SystemPage"), new("AxisControl", "轴控制", "AxisPage"), .. Groups]; _selectedMenu = Menus[0];
        SystemPage = new(this, _session);
        AxisPage = new AxisViewModel(this, _session);
        ExecuteCommand = new AsyncRelayCommand(
            ExecuteSelectedCommand,
            CanExecuteSelectedCommand,
            ReportError);
        ConfirmCommand = new AsyncRelayCommand(
            ConfirmExecution,
            CanConfirmExecution,
            ReportError);
        StopAxisCommand = new AsyncRelayCommand(
            ExecuteStopAxis,
            CanStopAxis,
            ReportError);
        ExportLogsCommand = new AsyncRelayCommand(
            ExportAsync,
            CanExportLogsToPath,
            ReportError);
        CancelCommand = new RelayCommand(
            ExecuteCancel,
            CanCancel);
        RestoreTemplateCommand = new RelayCommand(
            ExecuteRestoreTemplate,
            CanRestoreTemplate);
        ClearSearchCommand = new RelayCommand(
            ExecuteClearSearch,
            CanClearSearch);
        ClearLogsCommand = new RelayCommand(
            ExecuteClearLogs,
            CanClearLogs);
        FilterCommands();
        _clock.Tick += OnClockTick; _clock.Start();
    }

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
    private string _status = "请在系统页面连接控制器。";
    public IReadOnlyList<DiagnosticGroup> Groups { get; } = [new("Axis", "轴指令"), new("Io", "IO 指令"), new("Pdo", "PDO 指令"), new("Sdo", "SDO 指令")];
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
    public SystemViewModel SystemPage { get; }
    public AxisViewModel AxisPage { get; }
    // 系统指令仅由首页固定操作调用，不再出现在分类页面或全局搜索中。
    public IReadOnlyList<YkDiagnosticCommand> Commands => _session.Commands.Where(command => command.Group != "System").ToArray();
    public ObservableCollection<YkDiagnosticCommand> VisibleCommands { get; } = [];
    public ReadOnlyObservableCollection<string> Logs { get; }
    public bool IsConnected => _session.IsConnected;
    public bool IsControllerConnected => _session.IsControllerConnected;
    public bool IsBusy => _busy > 0;
    public bool IsClosing => _closing;
    public bool IsConfirmationPending => _pending.HasValue;
    public bool IsEditable => !IsBusy && !_closing && !IsConfirmationPending;
    public string ConnectionText => IsConnected ? "Runtime 通道已打开" : IsControllerConnected ? "控制器已连接 · 通道未打开" : "控制器未连接";
    public string CurrentTime => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    public string Version => "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");
    public string CommandCount => $"{VisibleCommands.Count} / {Commands.Count} 条指令";
    public bool CanExportLogs => _logs.Count > 0 && !_closing;
    public string LogText => string.Join(Environment.NewLine, _logs);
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
    /// <summary>仅在连接可用、已选择指令且页面可编辑时允许创建执行请求。</summary>
    private bool CanExecuteSelectedCommand(object? parameter)
    {
        return IsEditable && IsConnected && SelectedCommand is not null;
    }

    /// <summary>待确认请求存在且连接可用、未关闭、未忙碌时允许确认下发。</summary>
    private bool CanConfirmExecution(object? parameter)
    {
        return IsConfirmationPending && !_closing && !IsBusy && IsConnected;
    }

    /// <summary>连接可用且未开始关闭时允许停止轴，忙碌状态不阻止停止请求。</summary>
    private bool CanStopAxis(object? parameter)
    {
        return !_closing && IsConnected;
    }

    /// <summary>导出参数必须为路径字符串，且当前存在日志并未进入关闭流程。</summary>
    private bool CanExportLogsToPath(object? parameter)
    {
        return parameter is string && _logs.Count > 0 && !_closing;
    }

    /// <summary>丢弃尚未下发的确认请求，并同步提示及命令状态。</summary>
    private void ExecuteCancel(object? parameter)
    {
        _pending = null;
        StatusMessage = "已取消，未下发指令。";
        Notify();
    }

    /// <summary>仅在存在待确认请求且窗口尚未关闭时允许取消请求。</summary>
    private bool CanCancel(object? parameter)
    {
        return IsConfirmationPending && !_closing;
    }

    /// <summary>用当前指令的参数模板替换编辑内容，未选指令时恢复为空 JSON 对象。</summary>
    private void ExecuteRestoreTemplate(object? parameter)
    {
        ParameterJson = SelectedCommand?.ParameterTemplate ?? "{}";
    }

    /// <summary>仅在页面可编辑且已选择指令时允许恢复参数模板。</summary>
    private bool CanRestoreTemplate(object? parameter)
    {
        return IsEditable && SelectedCommand is not null;
    }

    /// <summary>清空搜索文本，由绑定属性触发指令列表重新筛选。</summary>
    private void ExecuteClearSearch(object? parameter)
    {
        SearchText = "";
    }

    /// <summary>页面可编辑且搜索文本非空时允许清除筛选条件。</summary>
    private bool CanClearSearch(object? parameter)
    {
        return IsEditable && SearchText.Length > 0;
    }

    /// <summary>清除当前窗口缓存的日志，并刷新导出及清除按钮状态。</summary>
    private void ExecuteClearLogs(object? parameter)
    {
        _logs.Clear();
        OnPropertyChanged(nameof(LogText));
        Notify();
    }

    /// <summary>窗口尚未进入关闭流程且存在日志时允许清除显示内容。</summary>
    private bool CanClearLogs(object? parameter)
    {
        return _logs.Count > 0 && !_closing;
    }

    /// <summary>下发已捕获的指令与参数，避免后台操作重新读取可变界面输入。</summary>
    private string ExecuteDiagnosticCommand(YkDiagnosticCommand command, string json)
    {
        return _session.Execute(command.Key, json);
    }

    /// <summary>下发指定轴的停止请求；返回成功仅表示调用返回，需回读确认轴状态。</summary>
    private string StopAxis(uint axis)
    {
        _session.StopAxis(axis);
        return "停止指令已发送，请读取轴状态确认。";
    }

    /// <summary>通知底栏时间刷新，不参与控制器通讯或运行状态判断。</summary>
    private void OnClockTick(object? sender, EventArgs args) => OnPropertyChanged(nameof(CurrentTime));
    /// <summary>搜索有内容时跨分类匹配指令，否则按所选分类筛选，并尽量保留当前选择。</summary>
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
        finally
        {
            _filteringCommands = false;
        }
        if (!filtered.Contains(selected)) SelectedCommand = filtered.FirstOrDefault(command => command.IsReadOnly) ?? filtered.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedCommand));
        OnPropertyChanged(nameof(CommandCount)); ClearSearchCommand?.RaiseCanExecuteChanged();
    }
    /// <summary>校验并固定指令与参数；需要确认的请求暂存，其他请求交给统一执行入口。</summary>
    private Task ExecuteSelectedCommand(object? parameter)
    {
        return RequestDiagnosticCommand(SelectedCommand!.Key, ParameterJson);
    }

    /// <summary>首页快捷操作和指令页共用参数校验及确认快照，不改变指令页当前编辑内容。</summary>
    internal Task RequestDiagnosticCommand(string key, string json)
    {
        if (!IsEditable || !IsConnected) return Task.CompletedTask;
        var command = _session.Commands.SingleOrDefault(item => item.Key == key)
            ?? throw new ArgumentException("当前控制器不支持指令：" + key);
        command.ValidateParameters(json);
        if (command.RequiresConfirmation)
        {
            _pending = (command, json); StatusMessage = "请核对下方指令及参数，确认后下发。"; Notify();
            return Task.CompletedTask;
        }
        return RunAsync(
            command.Key + " " + json,
            () => ExecuteDiagnosticCommand(command, json));
    }
    /// <summary>下发此前暂存的指令与参数快照，并清除待确认状态。</summary>
    private Task ConfirmExecution(object? parameter)
    {
        var request = _pending!.Value; _pending = null; Notify();
        return RunAsync(
            request.Command.Key + " " + request.Json,
            () => ExecuteDiagnosticCommand(request.Command, request.Json));
    }
    /// <summary>校验并固定停止轴号，允许在其他调用忙碌时提交停止请求。</summary>
    private Task ExecuteStopAxis(object? parameter)
    {
        if (!uint.TryParse(StopAxisIndex, NumberStyles.None, CultureInfo.InvariantCulture, out var axis) || axis >= _session.AxisCapacity)
            throw new ArgumentException("停止轴号超出控制器范围。");
        return RunAsync(
            $"紧急停止轴 {axis}",
            () => StopAxis(axis),
            interrupt: true);
    }
    /// <summary>统一执行各页面操作并跟踪至真实返回，供忙碌门控、日志及关闭等待复用。</summary>
    /// <param name="title">用于请求日志及结果标题的操作说明。</param>
    /// <param name="operation">返回原始结果文本的同步 SDK 调用，由统一边界安排执行。</param>
    /// <param name="interrupt">是否允许在已有操作忙碌时提交请求，例如停止轴。</param>
    /// <param name="completed">SDK 成功返回后在界面线程更新页面结果的回调。</param>
    /// <returns>覆盖实际调用及完成回调的跟踪任务；关闭或忙碌拦截时返回已完成任务。</returns>
    internal Task RunAsync(string title, Func<string> operation, bool interrupt = false, Action<string>? completed = null)
    {
        if (_closing || !interrupt && IsBusy) return Task.CompletedTask;
        var task = RunCoreAsync(title, operation, completed); _active.Add(task);
        return TrackAsync(task);
    }
    /// <summary>等待任务真实结束，并在成功或失败后移除跟踪记录，供关闭流程正确等待。</summary>
    private async Task TrackAsync(Task task)
    {
        try
        {
            await task;
        }
        finally
        {
            _active.Remove(task);
        }
    }
    /// <summary>统一维护调用期间的忙碌状态、请求与返回日志，并在 UI 上应用结果和完成回调。</summary>
    private async Task RunCoreAsync(string title, Func<string> operation, Action<string>? completed)
    {
        _busy++; StatusMessage = "正在执行，请等待 SDK 返回…"; AddLog("请求 " + title); Notify();
        try
        {
            // SDK 同步调用可能阻塞，只在此执行边界进入线程池；任务始终跟踪，退出不丢弃句柄。
            var result = await Task.Run(operation);
            ResultTitle = title.Split(' ')[0];
            ResultJson = result;
            completed?.Invoke(result);
            StatusMessage = "调用成功；动作完成情况请以实际回读为准。";
            AddLog("返回 " + result);
        }
        catch (Exception error)
        {
            ReportError(error);
        }
        finally
        {
            _busy--;
            Notify();
        }
    }
    /// <summary>将操作异常显示为状态和完整失败详情，并记录到当前窗口日志。</summary>
    public void ReportError(Exception error)
    {
        StatusMessage = "操作失败：" + error.Message;
        ResultTitle = "失败详情"; ResultJson = error.ToString(); AddLog(StatusMessage);
    }
    /// <summary>为消息附加时间并保留最近 500 条，随后刷新日志显示和相关命令状态。</summary>
    private void AddLog(string message)
    {
        _logs.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}");
        while (_logs.Count > 500) _logs.RemoveAt(0);
        OnPropertyChanged(nameof(LogText)); Notify();
    }
    /// <summary>固定当前窗口的日志文本并跟踪写入任务，避免导出期间的新日志改变导出内容。</summary>
    private Task ExportAsync(object? path)
    {
        var task = WriteLogsAsync((string)path!, LogText); _active.Add(task);
        return TrackAsync(task);
    }
    /// <summary>以无 BOM 的 UTF-8 将日志快照写入目标文件，完成后更新导出提示。</summary>
    private async Task WriteLogsAsync(string path, string snapshot)
    {
        await File.WriteAllTextAsync(path, snapshot, new UTF8Encoding(false));
        StatusMessage = "当前窗口日志已导出。";
    }
    /// <summary>统一刷新共享会话状态与命令可用性，并将变化同步到系统页。</summary>
    private void Notify()
    {
        foreach (var name in new[] { nameof(IsBusy), nameof(IsEditable), nameof(IsConnected), nameof(IsControllerConnected), nameof(IsClosing), nameof(IsConfirmationPending), nameof(PendingSummary), nameof(ConnectionText), nameof(CanExportLogs) }) OnPropertyChanged(name);
        foreach (var command in new[] { ExecuteCommand, ConfirmCommand, StopAxisCommand, ExportLogsCommand }) command?.RaiseCanExecuteChanged();
        foreach (var command in new[] { CancelCommand, RestoreTemplateCommand, ClearSearchCommand, ClearLogsCommand }) command?.RaiseCanExecuteChanged();
        SystemPage.RefreshState();
        AxisPage.RefreshState();
    }
    /// <summary>复用当前关闭任务；上次关闭失败或取消后允许重新尝试释放资源。</summary>
    public Task ShutdownAsync()
    {
        // 即使后台释放极快地失败，也不能把已失败任务永久缓存，下一次关闭仍应重试。
        if (_shutdown is { IsFaulted: true } or { IsCanceled: true }) _shutdown = null;
        return _shutdown ??= ShutdownCoreAsync();
    }
    /// <summary>阻止新请求，等待已跟踪操作结束后释放会话并停止时钟；失败时恢复可重试状态。</summary>
    private async Task ShutdownCoreAsync()
    {
        _closing = true; _pending = null; Notify();
        try
        {
            await Task.WhenAll(_active.ToArray());
            await Task.Run(_session.Dispose);
            _clock.Stop();
            _clock.Tick -= OnClockTick;
        }
        catch
        {
            // 释放失败保留窗口和完整错误供处理，并允许用户再次关闭重试。
            _closing = false;
            _shutdown = null;
            Notify();
            throw;
        }
    }
    #endregion
}
