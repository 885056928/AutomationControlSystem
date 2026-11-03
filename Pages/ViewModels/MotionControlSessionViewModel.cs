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
    /// <summary>会话未进入关闭流程且当前用户具备指定权限时才允许访问。</summary>
    public bool HasAccess(string permission) => !_closing && _users.HasPermission(permission);
    /// <summary>在指定权限有效且会话空闲时允许普通操作。</summary>
    public bool NormalAvailable(string permission) => HasAccess(permission) && !IsBusy;
    /// <summary>创建共用会话鉴权、忙碌限制及异常反馈的异步命令。</summary>
    public AsyncRelayCommand CreateCommand(string permission, Func<CancellationToken, Task<MotionOperationResult>> operation,
        Func<bool>? canExecute = null, bool interrupt = false)
    {
        return new AsyncRelayCommand(
            ExecuteCommandAsync,
            CanExecuteCommand,
            ReportError);

        // 保留公共工厂的动态权限、操作和可执行条件，在每次调用时读取最新会话状态。
        // 将工厂创建命令的操作提交到会话统一执行和跟踪。
        Task ExecuteCommandAsync(object? parameter) => ExecuteAsync(permission, operation, interrupt);
        // 按最新权限、忙碌状态和调用方条件判断命令是否可执行。
        bool CanExecuteCommand(object? parameter) => HasAccess(permission) && (interrupt || !IsBusy) && (canExecute?.Invoke() ?? true);
    }

    /// <summary>执行前重新鉴权并检查忙碌限制，通过后启动受会话跟踪的操作。</summary>
    public Task ExecuteAsync(string permission, Func<CancellationToken, Task<MotionOperationResult>> operation, bool interrupt = false)
    {
        // 执行前再次鉴权；不能仅依赖按钮上一次计算的可用状态。
        if (!HasAccess(permission)) { SetStatus("Permission_Denied"); return Task.CompletedTask; }
        if (!interrupt && IsBusy) { SetStatus("Motion_Busy"); return Task.CompletedTask; }
        return StartTrackedAsync(operation, interrupt);
    }
    /// <summary>主窗口首次显示后执行系统连接；独立于手动运控权限，但仍受登录、关闭及任务回收约束。</summary>
    public Task InitializeAsync() => _initializationTask ??= InitializeCoreAsync();
    /// <summary>确认仍处于登录状态，等待已有任务结束后发起启动连接并保留失败原因。</summary>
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
            catch (Exception error)
            {
                InitializationError = error.Message;
                throw;
            }
        }, false);
    }
    /// <summary>普通操作先标记忙碌，再启动并登记任务以供关闭流程等待。</summary>
    private Task StartTrackedAsync(Func<CancellationToken, Task<MotionOperationResult>> operation, bool interrupt, bool reportCompletion = true)
    {
        if (!interrupt) _busy = true;
        Notify();
        var task = ExecuteCoreAsync(operation, interrupt, reportCompletion);
        _tasks.Add(task);
        return TrackAsync(task);
    }
    /// <summary>等待操作结束，并确保成功或失败后均从会话跟踪集合移除任务。</summary>
    private async Task TrackAsync(Task task)
    {
        try
        {
            await task;
        }
        finally
        {
            _tasks.Remove(task);
        }
    }
    /// <summary>使用会话取消标记执行操作，统一反馈结果、处理异常并恢复普通操作的空闲状态。</summary>
    private async Task ExecuteCoreAsync(Func<CancellationToken, Task<MotionOperationResult>> operation, bool interrupt, bool reportCompletion)
    {
        try
        {
            var previousStatus = _statusVersion;
            var result = await operation(_lifetime.Token);
            // 输入校验提供具体原因时保留该反馈，避免通用拒绝消息覆盖它。
            if (!result.Success)
            {
                if (_statusVersion == previousStatus) SetStatus("Motion_Rejected");
                return;
            }
            // 管理器在操作后回读状态，成功反馈只对应已确认的快照。
            if (reportCompletion && _statusVersion == previousStatus) SetStatus("Motion_Done");
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            SetStatus("Motion_Cancelled");
        }
        catch (Exception exception)
        {
            IsStateConfirmed = false;
            ReportError(exception);
        }
        finally
        {
            if (!interrupt) _busy = false;
            Notify();
        }
    }
    /// <summary>自动回读不改变按钮忙碌状态和成功提示，仍跟踪任务及报告真实读取失败。</summary>
    public Task RefreshReadbackAsync(string permission)
    {
        if (!HasAccess(permission) || IsBusy) return Task.CompletedTask;
        return StartTrackedAsync(RefreshRuntimeDataAsync, true, false);
    }
    /// <summary>在指定权限和普通操作限制下刷新控制器运行状态。</summary>
    public Task RefreshAsync(string permission) => ExecuteAsync(permission, RefreshRuntimeDataAsync);
    /// <summary>等待管理器回读运行状态后返回刷新成功结果。</summary>
    private async Task<MotionOperationResult> RefreshRuntimeDataAsync(CancellationToken token)
    {
        await _manager.RefreshRuntimeDataAsync(token);
        return MotionOperationResult.Ok("Refreshed");
    }
    /// <summary>更新状态资源键及版本，防止后续通用结果覆盖本次明确反馈。</summary>
    public void SetStatus(string key) { _statusKey = key; _statusVersion++; OnPropertyChanged(nameof(StatusMessage)); }
    /// <summary>记录运控异常并将会话状态设为操作失败。</summary>
    internal void ReportError(Exception exception)
    {
        _logs?.Alarm("运控操作失败", "MotionControl", exception: exception);
        SetStatus("Motion_Failed");
    }
    /// <summary>收到新快照后在界面线程确认状态有效，并通知快照和会话属性更新。</summary>
    private void OnSnapshotChanged(object? sender, MotionRuntimeSnapshotChangedEventArgs args)
    {
        // 在界面线程标记快照已确认，并通知会话状态和快照绑定更新。
        void Apply() { IsStateConfirmed = true; Notify(); OnPropertyChanged(nameof(Snapshot)); }
        if (_dispatcher is not null && !_dispatcher.CheckAccess()) _dispatcher.Invoke(Apply);
        else Apply();
    }
    /// <summary>语言变化后通知连接文本和会话状态等绑定重新读取。</summary>
    private void OnLanguageChanged(object? sender, EventArgs args) => Notify();
    /// <summary>权限变化后通知会话状态绑定更新，供页面重新评估操作权限。</summary>
    public void RefreshAccess() => Notify();
    /// <summary>统一通知连接、忙碌、状态确认及本地化提示相关的属性绑定。</summary>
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
    /// <summary>模块退出等待期间先停止接收界面操作，保留控制器供模块完成清理。</summary>
    public void BeginShutdown()
    {
        _closing = true;
        Notify();
    }
    /// <summary>复用唯一的关闭任务，避免重复取消、释放管理器和会话资源。</summary>
    public Task ShutdownAsync() => _shutdownTask ??= ShutdownCoreAsync();
    /// <summary>阻止新操作并取消会话任务，等待全部任务结束后释放管理器、事件订阅及取消资源。</summary>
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
