using System.Runtime.ExceptionServices;
using Motion.Models;

namespace Motion.Abstractions;

/// <summary>设备业务模块的公共抽象基类，供主模块、一级模块及各级子模块统一继承。</summary>
public abstract class ModuleBase : IAsyncDisposable
{
    private readonly object _lifecycleGate = new();
    // 周期用于两轮业务之间的调度，退出依靠取消信号及真实完成通知，不靠延时猜测。
    private static readonly TimeSpan LoopInterval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(5);
    private Thread? _thread;
    private CancellationTokenSource? _cancellation;
    private Task _completion = Task.CompletedTask;
    private Task? _cancellationTask;
    private Task? _exitTask;
    private Exception? _lastException;
    private bool _stopping;
    private bool _disposed;
    private bool _resourcesDisposed;
    private ModuleState _state = ModuleState.Idle;
    private ModuleState? _pendingState;

    /// <summary>模块名称，与具体类名一致，用于模块集合中的字符串查找。</summary>
    public string Name => GetType().Name;

    /// <summary>当前执行或驻留的状态；运行中的切换请求在下一轮开始时生效。</summary>
    public ModuleState State
    {
        get
        {
            lock (_lifecycleGate) return _state;
        }
    }

    /// <summary>请求状态切换，不中断正在执行的单轮动作；未启动时直接设置初始状态。</summary>
    /// <remarks>相同请求合并；已有不同待处理请求时明确拒绝，避免悄悄丢弃阶段。</remarks>
    public void ChangeState(ModuleState state)
    {
        if (!Enum.IsDefined(state)) throw new ArgumentOutOfRangeException(nameof(state), state, "未定义的模块状态。");
        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopping) throw new InvalidOperationException("模块正在退出，不能切换状态。");
            if (_thread is not { IsAlive: true })
            {
                _state = state;
                _pendingState = null;
                return;
            }
            if (_state == state || _pendingState == state) return;
            if (_pendingState.HasValue) throw new InvalidOperationException("模块已有待处理的状态切换，请等待其生效后再请求其他状态。");
            _pendingState = state;
        }
    }

    /// <summary>专用线程是否仍存活；请求退出并不代表在途业务已经结束。</summary>
    public bool IsRunning
    {
        get
        {
            lock (_lifecycleGate) return _thread is { IsAlive: true };
        }
    }

    /// <summary>最近一次循环异常，下一次启动时清空；退出等待也会重新抛出该异常。</summary>
    public Exception? LastException
    {
        get
        {
            lock (_lifecycleGate) return _lastException;
        }
    }

    /// <summary>初始化并启动本模块的独立循环线程，重复初始化不额外创建线程。</summary>
    public virtual void Initialize() => Start();

    /// <summary>启动循环；退出完成后可以重新启动，已释放的模块不可再次启动。</summary>
    /// <exception cref="InvalidOperationException">上一次退出仍在等待业务或取消回调完成。</exception>
    /// <exception cref="ObjectDisposedException">模块已经开始释放。</exception>
    public void Start()
    {
        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopping) throw new InvalidOperationException("模块正在退出，请等待退出完成后再启动。");
            if (_thread is { IsAlive: true }) return;

            _cancellation?.Dispose();
            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _completion = completion.Task;
            _cancellationTask = null;
            _exitTask = null;
            _lastException = null;
            _thread = new Thread(() => RunLoop(token, completion))
            {
                IsBackground = true,
                Name = GetType().Name + ".Loop"
            };
            try
            {
                _thread.Start();
            }
            catch
            {
                _thread = null;
                _cancellation.Dispose();
                _cancellation = null;
                _completion = Task.CompletedTask;
                throw;
            }
        }
    }

    /// <summary>请求取消并等待线程实际结束；并发退出共用同一任务，超时后允许再次等待。</summary>
    /// <remarks>从模块线程外调用并 await。超时不会强杀线程，需让单轮业务响应取消或设置设备调用超时。</remarks>
    /// <exception cref="TimeoutException">5 秒内单轮业务或取消回调未结束，线程与资源仍保留。</exception>
    public Task ExitAsync()
    {
        lock (_lifecycleGate)
        {
            if (_resourcesDisposed || _thread is null) return Task.CompletedTask;
            if (_thread == Thread.CurrentThread)
                throw new InvalidOperationException("不能在模块循环线程内等待自身退出，请由外部调用 ExitAsync。");
            if (_exitTask is not null) return _exitTask;

            _stopping = true;
            // 取消回调异步执行，避免在持有生命周期锁时执行子模块注册的业务回调。
            _cancellationTask ??= _cancellation!.CancelAsync();
            return _exitTask = ExitCoreAsync(_thread, _completion, _cancellationTask);
        }
    }

    private async Task ExitCoreAsync(Thread thread, Task completion, Task cancellationTask)
    {
        try
        {
            try
            {
                await Task.WhenAll(completion, cancellationTask).WaitAsync(ExitTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException error)
            {
                throw new TimeoutException($"模块 {GetType().Name} 在 5 秒内未完成退出，请检查循环业务或取消回调是否阻塞。", error);
            }

            Exception? failure;
            lock (_lifecycleGate) failure = _lastException;
            if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        }
        finally
        {
            // 完成通知在循环 finally 的最后发出，此后只等待 CLR 线程返回，不等待设备操作。
            if (completion.IsCompleted) thread.Join();
            lock (_lifecycleGate)
            {
                _stopping = thread.IsAlive || !cancellationTask.IsCompleted;
                if (_stopping) _exitTask = null;
            }
        }
    }

    private void RunLoop(CancellationToken cancellationToken, TaskCompletionSource completion)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                ExecuteStateCycle(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                ExecuteCycle(cancellationToken);
                if (cancellationToken.WaitHandle.WaitOne(LoopInterval)) break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 本模块的取消请求是正常退出，不作为循环故障报告。
        }
        catch (Exception error)
        {
            lock (_lifecycleGate) _lastException = error;
        }
        finally
        {
            // 退出或故障终止本轮运行，未执行的切换请求不可在重启时悄悄恢复。
            lock (_lifecycleGate) _pendingState = null;
            completion.TrySetResult();
        }
    }

    /// <summary>按状态执行本轮动作，动作真实完成才进入完成状态；完成状态不自动串联下一阶段。</summary>
    private void ExecuteStateCycle(CancellationToken cancellationToken)
    {
        ModuleState state;
        lock (_lifecycleGate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_pendingState.HasValue)
            {
                _state = _pendingState.Value;
                _pendingState = null;
            }
            state = _state;
        }

        ModuleState completedState;
        switch (state)
        {
            case ModuleState.Homing:
                completedState = ModuleState.HomingCompleted;
                break;
            case ModuleState.BeforeRotation:
                completedState = ModuleState.BeforeRotationCompleted;
                break;
            case ModuleState.Rotating:
                completedState = ModuleState.RotationCompleted;
                break;
            case ModuleState.AfterRotation:
                completedState = ModuleState.AfterRotationCompleted;
                break;
            case ModuleState.Idle:
                completedState = ModuleState.IdleCompleted;
                break;
            default:
                return;
        }
        if (!ExecuteLoopAction(state, cancellationToken)) return;

        lock (_lifecycleGate)
        {
            // 退出请求与完成回填使用同一把锁；已取消的动作不能被标记为完成。
            cancellationToken.ThrowIfCancellationRequested();
            _state = completedState;
            // 保留在途动作期间收到的切换请求，下一轮应用，旧结果不能覆盖新请求。
        }
    }

    /// <summary>循环线程的单轮业务入口，默认按当前阶段分发动作；允许模块重写自己的判断流程。</summary>
    /// <param name="state">本轮已应用切换请求后的状态快照。</param>
    /// <param name="cancellationToken">模块退出的取消信号。</param>
    /// <returns>本轮阶段是否真实完成；返回 true 后由基类回填对应完成状态。</returns>
    /// <remarks>切换请求的应用、完成状态及线程退出仍由基类统一处理，重写时无需另建循环线程。</remarks>
    protected virtual bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
    {
        return state switch
        {
            ModuleState.Homing => ExecuteHome(cancellationToken),
            ModuleState.BeforeRotation => ExecuteBeforeRotation(cancellationToken),
            ModuleState.Rotating => ExecuteRotation(cancellationToken),
            ModuleState.AfterRotation => ExecuteAfterRotation(cancellationToken),
            ModuleState.Idle => ExecuteIdle(cancellationToken),
            _ => false
        };
    }

    /// <summary>回零动作。真实完成返回 true；未完成返回 false，下轮继续调用，默认不报告完成。</summary>
    protected virtual bool ExecuteHome(CancellationToken cancellationToken) => false;

    /// <summary>旋转前动作。真实完成返回 true；未完成返回 false，下轮继续调用，默认不报告完成。</summary>
    protected virtual bool ExecuteBeforeRotation(CancellationToken cancellationToken) => false;

    /// <summary>旋转中动作。真实完成返回 true；未完成返回 false，下轮继续调用，默认不报告完成。</summary>
    protected virtual bool ExecuteRotation(CancellationToken cancellationToken) => false;

    /// <summary>旋转后动作。真实完成返回 true；未完成返回 false，下轮继续调用，默认不报告完成。</summary>
    protected virtual bool ExecuteAfterRotation(CancellationToken cancellationToken) => false;

    /// <summary>空闲动作。真实完成返回 true；未完成返回 false，下轮继续调用，默认不报告完成。</summary>
    protected virtual bool ExecuteIdle(CancellationToken cancellationToken) => false;

    /// <summary>状态动作之后执行的通用周期扩展，保留既有单轮入口；阶段业务应重写对应动作方法。</summary>
    /// <remarks>此处不在界面线程执行；更新 UI 时需由调用方遵守框架线程约束。</remarks>
    protected virtual void ExecuteCycle(CancellationToken cancellationToken)
    {
    }

    /// <summary>阻止后续启动，等待循环和取消回调结束后释放资源；退出超时后可再次调用重试。</summary>
    public async ValueTask DisposeAsync()
    {
        lock (_lifecycleGate)
        {
            if (_resourcesDisposed) return;
            _disposed = true;
        }
        try
        {
            await ExitAsync().ConfigureAwait(false);
        }
        finally
        {
            lock (_lifecycleGate)
            {
                if (_thread is not { IsAlive: true } && _cancellationTask is not { IsCompleted: false })
                {
                    _cancellation?.Dispose();
                    _cancellation = null;
                    _resourcesDisposed = true;
                }
            }
        }
    }
}
