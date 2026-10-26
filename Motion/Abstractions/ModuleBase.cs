using System.Runtime.ExceptionServices;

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
    public void Initialize() => Start();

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
            completion.TrySetResult();
        }
    }

    /// <summary>在模块专用线程执行一轮业务。子类应响应取消，并为阻塞的设备调用设置超时。</summary>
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
