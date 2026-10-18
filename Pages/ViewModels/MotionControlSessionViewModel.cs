using System.Windows;
using Common.Logging;
using Common.Mvvm;
using Common.Services;
using Language.Services;
using Motion.Models;
using Motion.Services;
using RunTimeData.Models;

namespace Pages.ViewModels;

public sealed class MotionControlSessionViewModel : ObservableObject
{
    public MotionControlSessionViewModel(MotionControlManager manager, IUserService users, ILogService? logs)
    {
        _manager = manager;
        _users = users;
        _logs = logs;
        _manager.RuntimeDataStore.SnapshotChanged += OnSnapshotChanged;
        LanguageManager.LanguageChanged += OnLanguageChanged;
    }

    #region 属性
    private readonly MotionControlManager _manager;
    private readonly IUserService _users;
    private readonly ILogService? _logs;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly HashSet<Task> _tasks = [];
    private readonly System.Windows.Threading.Dispatcher? _dispatcher = Application.Current?.Dispatcher;
    private Task? _shutdownTask;
    private Task? _initializationTask;
    private bool _closing;
    private bool _busy;
    private int _statusVersion;
    private string _statusKey = "Motion_Ready";
    public MotionControlManager Manager => _manager;
    public MotionRuntimeSnapshot Snapshot => _manager.RuntimeDataStore.Current;
    public bool IsConnected => _manager.ConnectionState == MotionConnectionState.Connected;
    public bool IsBusy => _busy;
    public bool IsStateConfirmed { get; private set; }
    public string InitializationError { get; private set; } = string.Empty;
    public string ControllerName => _manager.ControllerName;
    public string ConnectionText => LanguageManager.GetString(IsConnected ? "Motion_Connected" : "Motion_Disconnected");
    public string StatusMessage => LanguageManager.GetString(_statusKey);
    #endregion

    #region 命令
    #endregion

    #region 方法
    public bool HasAccess(string permission) => !_closing && _users.HasPermission(permission);
    public bool NormalAvailable(string permission) => HasAccess(permission) && !IsBusy;
    public AsyncRelayCommand CreateCommand(string permission, Func<CancellationToken, Task<MotionOperationResult>> operation,
        Func<bool>? canExecute = null, bool interrupt = false)
    {
        return new AsyncRelayCommand(
            ExecuteCommandAsync,
            CanExecuteCommand,
            ReportError);

        // 保留公共工厂的动态权限、操作和可执行条件，在每次调用时读取最新会话状态。
        Task ExecuteCommandAsync(object? parameter) => ExecuteAsync(permission, operation, interrupt);
        bool CanExecuteCommand(object? parameter) => HasAccess(permission) && (interrupt || !IsBusy) && (canExecute?.Invoke() ?? true);
    }

    public Task ExecuteAsync(string permission, Func<CancellationToken, Task<MotionOperationResult>> operation, bool interrupt = false)
    {
        // 执行前再次鉴权；不能仅依赖按钮上一次计算的可用状态。
        if (!HasAccess(permission)) { SetStatus("Permission_Denied"); return Task.CompletedTask; }
        if (!interrupt && IsBusy) { SetStatus("Motion_Busy"); return Task.CompletedTask; }
        return StartTrackedAsync(operation, interrupt);
    }
    /// <summary>主窗口首次显示后执行系统连接；独立于手动运控权限，但仍受登录、关闭及任务回收约束。</summary>
    public Task InitializeAsync() => _initializationTask ??= InitializeCoreAsync();
    private async Task InitializeCoreAsync()
    {
        if (_closing || _users.CurrentUser is null) return;
        // 页面首次显示若已有配置回读，先等待完成，保持原有串行操作约束。
        if (_tasks.Count > 0) await Task.WhenAll(_tasks.ToArray());
        if (_closing || _users.CurrentUser is null) return;
        await StartTrackedAsync(async token =>
        {
            try
            {
                var result = await _manager.ConnectAsync(token);
                if (!result.Success)
                {
                    InitializationError = result.Message;
                    _logs?.Alarm("启动运控连接被拒绝", "MotionStartup", new { result.Message });
                }
                return result;
            }
            catch (Exception error) { InitializationError = error.Message; throw; }
        }, false);
    }
    private Task StartTrackedAsync(Func<CancellationToken, Task<MotionOperationResult>> operation, bool interrupt)
    {
        if (!interrupt) _busy = true;
        Notify();
        var task = ExecuteCoreAsync(operation, interrupt);
        _tasks.Add(task);
        return TrackAsync(task);
    }
    private async Task TrackAsync(Task task)
    {
        try { await task; }
        finally { _tasks.Remove(task); }
    }
    private async Task ExecuteCoreAsync(Func<CancellationToken, Task<MotionOperationResult>> operation, bool interrupt)
    {
        try
        {
            var previousStatus = _statusVersion;
            var result = await operation(_lifetime.Token);
            // 输入校验提供具体原因时保留该反馈，避免通用拒绝消息覆盖它。
            if (!result.Success) { if (_statusVersion == previousStatus) SetStatus("Motion_Rejected"); return; }
            // 管理器在操作后回读状态，成功反馈只对应已确认的快照。
            if (_statusVersion == previousStatus) SetStatus("Motion_Done");
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { SetStatus("Motion_Cancelled"); }
        catch (Exception exception) { IsStateConfirmed = false; ReportError(exception); }
        finally { if (!interrupt) _busy = false; Notify(); }
    }
    public Task RefreshAsync(string permission) => ExecuteAsync(permission, RefreshRuntimeDataAsync);
    private async Task<MotionOperationResult> RefreshRuntimeDataAsync(CancellationToken token)
    {
        await _manager.RefreshRuntimeDataAsync(token);
        return MotionOperationResult.Ok("Refreshed");
    }
    public void SetStatus(string key) { _statusKey = key; _statusVersion++; OnPropertyChanged(nameof(StatusMessage)); }
    internal void ReportError(Exception exception)
    {
        _logs?.Alarm("运控操作失败", "MotionControl", exception: exception);
        SetStatus("Motion_Failed");
    }
    private void OnSnapshotChanged(object? sender, MotionRuntimeSnapshotChangedEventArgs args)
    {
        void Apply() { IsStateConfirmed = true; Notify(); OnPropertyChanged(nameof(Snapshot)); }
        if (_dispatcher is not null && !_dispatcher.CheckAccess()) _dispatcher.Invoke(Apply);
        else Apply();
    }
    private void OnLanguageChanged(object? sender, EventArgs args) => Notify();
    public void RefreshAccess() => Notify();
    private void Notify()
    {
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsStateConfirmed));
        OnPropertyChanged(nameof(ConnectionText));
        OnPropertyChanged(nameof(StatusMessage));
    }
    /// <summary>同步解除 UI 订阅；资源释放必须等待 ShutdownAsync 完成。</summary>
    public void DetachNotifications()
    {
        _manager.RuntimeDataStore.SnapshotChanged -= OnSnapshotChanged;
        LanguageManager.LanguageChanged -= OnLanguageChanged;
    }
    public Task ShutdownAsync() => _shutdownTask ??= ShutdownCoreAsync();
    private async Task ShutdownCoreAsync()
    {
        _closing = true;
        _lifetime.Cancel();
        Notify();
        try
        {
            // 等待已启动任务结束后才释放驱动，避免释放句柄与下发命令交叉。
            await Task.WhenAll(_tasks.ToArray());
            await _manager.DisposeAsync();
        }
        finally
        {
            DetachNotifications();
            _lifetime.Dispose();
        }
    }
    #endregion
}
