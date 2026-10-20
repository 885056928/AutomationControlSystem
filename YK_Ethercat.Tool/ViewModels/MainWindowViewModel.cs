using System.Reflection;
using System.Windows.Threading;
using Common.Mvvm;
using Hardware.Diagnostics;

namespace YK_Ethercat.Tool.ViewModels;

public sealed record DiagnosticGroup(string Id, string Title, string PageTemplateKey);

/// <summary>主窗口管理专用页面、控制器会话及确认流程，在退出时等待真实调用结束。</summary>
public sealed class MainWindowViewModel : ObservableObject
{
    public MainWindowViewModel(YkDiagnosticSession? session = null)
    {
        _session = session ?? new YkDiagnosticSession();
        Menus = [new("Connection", "系统", "SystemPage"), new("AxisControl", "轴控制", "AxisPage"), new("IoControl", "IO控制", "IoPage"), new("PdoSdoControl", "PDO/SDO", "PdoSdoPage")];
        _selectedMenu = Menus[0];
        SystemPage = new SystemViewModel(this, _session);
        AxisPage = new AxisViewModel(this, _session);
        IoPage = new IoViewModel(this, _session);
        PdoSdoPage = new PdoSdoViewModel(this, _session);
        ConfirmCommand = new AsyncRelayCommand(
            ConfirmExecution,
            CanConfirmExecution,
            ReportError);
        CancelCommand = new RelayCommand(
            ExecuteCancel,
            CanCancel);
        _clock.Tick += OnClockTick;
        _clock.Start();
    }

    #region 属性
    private readonly YkDiagnosticSession _session;
    private readonly HashSet<Task> _active = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private Task? _shutdown;
    private Task? _initialization;
    private bool _closing;
    private int _busy;
    private DiagnosticGroup _selectedMenu;
    private (string Title, string Json, Func<Task> Execute)? _pending;
    private string _status = "请在系统页面连接控制器。";
    public IReadOnlyList<DiagnosticGroup> Menus { get; }
    public DiagnosticGroup SelectedMenu
    {
        get => _selectedMenu;
        set
        {
            if (!IsEditable || !Menus.Contains(value) || !SetProperty(ref _selectedMenu, value)) return;
            OnPropertyChanged(nameof(CurrentPage));
        }
    }
    public DiagnosticGroup CurrentPage => SelectedMenu;
    public SystemViewModel SystemPage { get; }
    public AxisViewModel AxisPage { get; }
    public IoViewModel IoPage { get; }
    public PdoSdoViewModel PdoSdoPage { get; }
    public bool IsConnected => _session.IsConnected;
    public bool IsControllerConnected => _session.IsControllerConnected;
    public bool IsBusy => _busy > 0;
    public bool IsClosing => _closing;
    public bool IsConfirmationPending => _pending.HasValue;
    public bool IsEditable => !IsBusy && !_closing && !IsConfirmationPending;
    public string ConnectionText => IsConnected ? "Runtime 通道已打开" : IsControllerConnected ? "控制器已连接 · 通道未打开" : "控制器未连接";
    public string CurrentTime => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    public string Version => "v" + (Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");
    public string StatusMessage { get => _status; private set => SetProperty(ref _status, value); }
    public string PendingSummary => _pending is { } request ? request.Title + Environment.NewLine + request.Json : "";
    #endregion

    #region 命令
    public AsyncRelayCommand ConfirmCommand { get; }
    public RelayCommand CancelCommand { get; }
    #endregion

    #region 方法
    /// <summary>启动仅自动尝试一次连接；复用原命令的忙碌、异常与关闭等待机制，不后台重连。</summary>
    public Task InitializeAsync()
    {
        return _initialization ??= SystemPage.ConnectLocalCommand.ExecuteAsync(null);
    }

    /// <summary>待确认请求存在且连接可用、未关闭、未忙碌时允许确认下发。</summary>
    private bool CanConfirmExecution(object? parameter)
    {
        return IsConfirmationPending && !_closing && !IsBusy && IsConnected;
    }

    /// <summary>丢弃尚未下发的参数快照，取消不触发设备调用。</summary>
    private void ExecuteCancel(object? parameter)
    {
        _pending = null;
        StatusMessage = "已取消，未下发指令。";
        Notify();
    }

    private bool CanCancel(object? parameter) => IsConfirmationPending && !_closing;

    /// <summary>通知底栏时间刷新，不参与控制器通讯或运行状态判断。</summary>
    private void OnClockTick(object? sender, EventArgs args) => OnPropertyChanged(nameof(CurrentTime));

    /// <summary>专用页面共用参数校验及任务跟踪；轴页显式直接执行，系统复位仍使用默认确认流程。</summary>
    internal Task RequestDiagnosticCommand(string key, string json, bool requireConfirmation = true, string? operationTitle = null)
    {
        if (!IsEditable || !IsConnected) return Task.CompletedTask;
        var command = _session.Commands.SingleOrDefault(item => item.Key == key)
            ?? throw new ArgumentException("当前控制器不支持指令：" + key);
        command.ValidateParameters(json);
        var executionTitle = operationTitle ?? command.Key + " " + json;
        if (requireConfirmation && command.RequiresConfirmation)
        {
            return RequestConfirmedOperation(command.Key, json,
                () => RunAsync(executionTitle, () => _session.Execute(command.Key, json)));
        }
        return RunAsync(
            executionTitle,
            () => _session.Execute(command.Key, json));
    }

    /// <summary>复用同一确认面板保存整段操作的参数快照，确认前不启动设备任务。</summary>
    internal Task RequestConfirmedOperation(string title, string json, Func<Task> execute)
    {
        if (!IsEditable || !IsConnected) return Task.CompletedTask;
        _pending = (title, json, execute);
        StatusMessage = "请确认是否执行该操作。";
        Notify();
        return Task.CompletedTask;
    }

    /// <summary>仅使用此前捕获的参数，防止确认期间改变设备操作目标。</summary>
    private Task ConfirmExecution(object? parameter)
    {
        var request = _pending!.Value;
        // 复位可能重建原生 SDO 队列，确认后即废弃旧索引，失败也不能沿用。
        if (request.Title is "System.SysColdReset" or "System.SysWarmReset") PdoSdoPage.InvalidateSdoQueue();
        _pending = null;
        Notify();
        return request.Execute();
    }

    /// <summary>统一跟踪专用页面操作至真实返回，供忙碌门控及关闭等待复用。</summary>
    /// <param name="title">底栏执行中的操作说明。</param>
    /// <param name="operation">返回实际结果文本的同步设备调用。</param>
    /// <param name="interrupt">是否允许在其他操作忙碌时提交，例如停止轴。</param>
    /// <param name="completed">成功返回后在界面线程更新页面状态的回调。</param>
    /// <param name="reportStatus">自动读取不覆盖底栏中的操作结果，异常仍统一报告。</param>
    /// <param name="failed">失败时在恢复可编辑状态前清除失效的读取快照。</param>
    internal Task RunAsync(string title, Func<string> operation, bool interrupt = false, Action<string>? completed = null, bool reportStatus = true, Action? failed = null)
    {
        if (_closing || !interrupt && IsBusy) return Task.CompletedTask;
        var task = RunCoreAsync(title, operation, completed, reportStatus, failed);
        _active.Add(task);
        return TrackAsync(task);
    }

    /// <summary>关闭流程只等待仍未结束的设备任务。</summary>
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

    /// <summary>保持原有后台调用边界，将操作返回与错误直接显示在底栏。</summary>
    private async Task RunCoreAsync(string title, Func<string> operation, Action<string>? completed, bool reportStatus, Action? failed)
    {
        _busy++;
        if (reportStatus) StatusMessage = "正在执行：" + title;
        Notify();
        try
        {
            // SDK 同步调用可能阻塞，只在统一边界进入线程池；退出仍等待任务返回。
            var result = await Task.Run(operation);
            completed?.Invoke(result);
            if (reportStatus) StatusMessage = result;
        }
        catch (Exception error)
        {
            // 先使失败的读取快照失效，再恢复编辑，避免界面短暂沿用旧轴状态。
            failed?.Invoke();
            ReportError(error);
        }
        finally
        {
            _busy--;
            Notify();
        }
    }

    /// <summary>将操作失败显示在底栏，底栏悬停可查看完整消息。</summary>
    public void ReportError(Exception error)
    {
        StatusMessage = "操作失败：" + error.Message;
    }

    /// <summary>同步共享连接、忙碌与确认状态，专用页面不自行创建控制器或任务队列。</summary>
    private void Notify()
    {
        foreach (var name in new[] { nameof(IsBusy), nameof(IsEditable), nameof(IsConnected), nameof(IsControllerConnected), nameof(IsClosing), nameof(IsConfirmationPending), nameof(PendingSummary), nameof(ConnectionText) }) OnPropertyChanged(name);
        ConfirmCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
        SystemPage.RefreshState();
        AxisPage.RefreshState();
        IoPage.RefreshState();
        PdoSdoPage.RefreshState();
    }

    /// <summary>复用当前关闭任务；上次关闭失败或取消后允许再次回收资源。</summary>
    public Task ShutdownAsync()
    {
        if (_shutdown is { IsFaulted: true } or { IsCanceled: true }) _shutdown = null;
        return _shutdown ??= ShutdownCoreAsync();
    }

    /// <summary>阻止新请求，等待活动操作结束后释放控制器；失败时保留窗口供重试。</summary>
    private async Task ShutdownCoreAsync()
    {
        _closing = true;
        AxisPage.CancelReciprocation();
        IoPage.CancelScan();
        _pending = null;
        Notify();
        try
        {
            await Task.WhenAll(_active.ToArray());
            await Task.Run(_session.Dispose);
            AxisPage.StopAutomaticReading();
            IoPage.StopAutomaticReading();
            _clock.Stop();
            _clock.Tick -= OnClockTick;
        }
        catch
        {
            _closing = false;
            _shutdown = null;
            Notify();
            throw;
        }
    }
    #endregion
}
