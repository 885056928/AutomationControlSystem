using System.Runtime.ExceptionServices;
using Motion.Models;
using Motion.Services;
using RunTimeData.Models;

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
    private volatile bool _runPaused;
    private bool _disposed;
    private bool _resourcesDisposed;
    private ModuleDeviceContext? _devices;
    private long _homeCompletionCount;
    private long _rotationCompletionCount;
    private long _stateCompletionCount;
    private ModuleState? _activePhase;
    private ModuleBase[]? _phaseChildren;
    private long[]? _completionBaseline;

    private ModuleState _state = ModuleState.Idle;
    private ModuleState? _pendingState;
    private ModuleState? _phaseTestState;
    private bool _cancelPhaseTest;

    private bool ResourcesReleased
    {
        get
        {
            lock (_lifecycleGate) return _resourcesDisposed;
        }
    }

    /// <summary>注册时指定的唯一标识，供同类型的多个工位实例分别查找。</summary>
    internal string? RegistrationName { get; init; }

    /// <summary>模块标识，未指定注册名称时使用具体类名。</summary>
    public string Name => RegistrationName ?? GetType().Name;

    /// <summary>当前模块独立的子模块集合，与公共集合共享实例；初始化及释放沿该集合递归执行。</summary>
    public ModuleCollection Modules { get; } = new ModuleCollection(Array.Empty<ModuleBase>());

    /// <summary>本模块及其子模块共用的设备集合，开始执行后保持同一个上下文。</summary>
    public ModuleDeviceContext Devices => Volatile.Read(ref _devices) ?? ModuleDeviceContext.Empty;

    /// <summary>按轴名称从最新快照查找轴，找不到或名称有歧义时返回 null。</summary>
    public AxisRuntimeState? FindAxis(string? axisName) => FindUnique(Devices.Axes, axisName, static axis => axis.AxisId);

    /// <summary>按 IO 编号从最新快照查找输入或输出点，找不到或编号有歧义时返回 null。</summary>
    public DigitalIoRuntimeState? FindIoPoint(string? pointId) => FindUnique(Devices.IoPoints, pointId, static point => point.PointId);

    /// <summary>按编号查找已绑定的电磁阀控制对象，找不到时返回 null。</summary>
    public SolenoidValveControl? FindSolenoidValve(string? valveId) =>
        string.IsNullOrWhiteSpace(valveId) ? null : Devices.SolenoidValves.GetValueOrDefault(valveId.Trim());

    /// <summary>按名称查找已绑定的示教点，找不到时返回 null。</summary>
    public ModuleTeachPoint? FindTeachPoint(string? pointName) =>
        string.IsNullOrWhiteSpace(pointName) ? null : Devices.TeachPoints.GetValueOrDefault(pointName.Trim());

    private static T? FindUnique<T>(IReadOnlyList<T> items, string? key, Func<T, string> getId) where T : class
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        var id = key.Trim();
        T? match = null;
        foreach (var item in items)
        {
            if (!string.Equals(getId(item), id, StringComparison.OrdinalIgnoreCase)) continue;
            // 编号不唯一时不猜测物理点位，避免调用者拿错对象。
            if (match is not null) return null;
            match = item;
        }
        return match;
    }

    /// <summary>已完成的回零次数，用于区分本轮请求与上一次回零完成状态。</summary>
    public long HomeCompletionCount => Interlocked.Read(ref _homeCompletionCount);

    /// <summary>已完成的运行次数，供界面区分本轮开始与上一次运行完成状态。</summary>
    public long RotationCompletionCount => Interlocked.Read(ref _rotationCompletionCount);

    /// <summary>状态动作成功完成的总次数，子模块阶段调度据此区分本轮与上一次完成结果。</summary>
    public long StateCompletionCount => Interlocked.Read(ref _stateCompletionCount);

    /// <summary>旋转阶段是否协作暂停，不中断已进入的单轮动作，也不影响回零。</summary>
    public bool IsRunPaused => _runPaused;

    /// <summary>递归暂停或继续自身及私有子模块的旋转动作，阶段和在途操作保持原值。</summary>
    public virtual void SetRunPaused(bool paused)
    {
        _runPaused = paused;
        foreach (var module in Modules.Values) module.SetRunPaused(paused);
    }

    /// <summary>空闲状态已生效且不存在待处理请求，不能仅凭旧的空闲快照判断结束完成。</summary>
    public bool IsIdle
    {
        get
        {
            lock (_lifecycleGate) return !_pendingState.HasValue && _state is ModuleState.Idle or ModuleState.IdleCompleted;
        }
    }

    /// <summary>结束已暂停的运行，将自身和子模块的待执行阶段替换为空闲，不终止循环线程。</summary>
    protected void EndPausedRun()
    {
        lock (_lifecycleGate)
        {
            if (!_runPaused) throw new InvalidOperationException("只能结束已暂停的生产流程。");
            // 暂停时旧阶段可能仍在排队，结束生产必须覆盖旧请求，防止再次开始后恢复旧动作。
            if (_thread is { IsAlive: true }) _pendingState = ModuleState.Idle;
            else
            {
                // 故障停止的模块已没有循环消费请求，直接转为空闲，保留 LastException 供上层报告。
                _state = ModuleState.Idle;
                _pendingState = null;
            }
        }
        foreach (var module in Modules.Values) module.EndPausedRun();
    }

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

    /// <summary>本模块及子模块线程已启动且没有未完成动作，才能受理独立阶段测试。</summary>
    public bool CanTestPhase
    {
        get
        {
            lock (_lifecycleGate)
            {
                if (_disposed || _stopping || _thread is not { IsAlive: true } || _pendingState.HasValue || _phaseTestState.HasValue ||
                    _state is not (ModuleState.Idle or ModuleState.IdleCompleted or ModuleState.HomingCompleted or
                        ModuleState.BeforeRotationCompleted or ModuleState.RotationCompleted or ModuleState.AfterRotationCompleted or
                        ModuleState.LoadingCompleted or ModuleState.UnloadingCompleted)) return false;
            }
            return Modules.Values.All(module => module.CanTestPhase);
        }
    }

    /// <summary>判断该模块提供哪些独立阶段测试。上下料模式可提供额外的上料与下料入口。</summary>
    public virtual bool SupportsPhaseTest(ModuleState state) =>
        state is ModuleState.Homing or ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation;

    /// <summary>仅请求一个阶段测试并返回完成次数基线，业务仍在原模块线程执行，不直接调用设备动作。</summary>
    public long RequestPhaseTest(ModuleState state)
    {
        if (!SupportsPhaseTest(state))
            throw new ArgumentOutOfRangeException(nameof(state), "当前模块不支持此阶段测试。");
        if (!CanTestPhase) throw new InvalidOperationException($"模块 {Name} 或子模块尚未就绪，或仍有未完成流程。");
        long baseline;
        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_pendingState.HasValue || _phaseTestState.HasValue) throw new InvalidOperationException("模块已有待处理请求。");
            baseline = _stateCompletionCount;
            _phaseTestState = state;
            _cancelPhaseTest = false;
            _pendingState = state;
        }
        SetRunPaused(false);
        return baseline;
    }

    /// <summary>协作停止测试，阻止后续动作并转为空闲；已经进入的设备调用必须自行返回，不能强杀线程。</summary>
    public void CancelPhaseTest()
    {
        lock (_lifecycleGate)
        {
            if (!_phaseTestState.HasValue) return;
            _cancelPhaseTest = true;
        }
        MarkPhaseTestCancellation();
        SetRunPaused(true);
        EndPausedRun();
    }

    private void MarkPhaseTestCancellation()
    {
        lock (_lifecycleGate) _cancelPhaseTest = true;
        foreach (var module in Modules.Values) module.MarkPhaseTestCancellation();
    }

    /// <summary>阶段下发与测试停止标记串行，防止停止后又覆盖子模块的空闲请求。</summary>
    protected bool TryRequestChildPhase(ModuleBase child, ModuleState state)
    {
        lock (_lifecycleGate)
        {
            if (_cancelPhaseTest) return false;
            child.ChangeState(state);
            return true;
        }
    }

    /// <summary>供包含内部等待的阶段响应测试停止；整机正常流程仍使用原有退出取消信号。</summary>
    protected bool IsPhaseTestCancellationRequested
    {
        get
        {
            lock (_lifecycleGate) return _cancelPhaseTest;
        }
    }

    /// <summary>默认测试入口复用模块原有阶段动作；主模块重写以避免单阶段测试启动整机生产循环。</summary>
    protected virtual bool ExecutePhaseTest(ModuleState state, CancellationToken cancellationToken)
    {
        return ExecuteLoopAction(state, cancellationToken);
    }

    /// <summary>确认阶段已经生效或已排队，供派生模块处理紧随开始请求的运行控制。</summary>
    protected bool IsCurrentOrPendingState(ModuleState state)
    {
        lock (_lifecycleGate) return _state == state || _pendingState == state;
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

    /// <summary>传入设备集合后再执行原有初始化，具体工位进入初始化时即可访问设备。</summary>
    public void Initialize(ModuleDeviceContext devices)
    {
        BindDevices(devices);
        Initialize();
    }

    protected void BindDevices(ModuleDeviceContext devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!ReferenceEquals(_devices, devices))
            {
                if (_devices is not null || _stopping || _thread is { IsAlive: true })
                    throw new InvalidOperationException($"模块 {Name} 已绑定设备或正在执行，无法更换设备上下文。");
                Volatile.Write(ref _devices, devices);
            }
        }

        // 重试也核对全部已有子模块，避免首次绑定中途报错后直接放行。
        foreach (var module in Modules.Values) module.BindDevices(devices);
    }

    /// <summary>为绑定上下文后才登记的工位补上同一设备对象。</summary>
    protected void ShareDevicesWith(ModuleBase module)
    {
        if (Volatile.Read(ref _devices) is { } devices) module.BindDevices(devices);
    }

    /// <summary>依次初始化私有集合中的模块，再启动本模块线程；重复初始化不额外创建线程。</summary>
    public virtual void Initialize()
    {
        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopping) throw new InvalidOperationException("模块正在退出，请等待退出完成后再初始化。");
        }
        foreach (var module in Modules.Values)
        {
            module.Initialize();
        }
        Start();
    }

    /// <summary>向公共集合与当前模块的私有集合登记同一个模块实例，已有实例复用。</summary>
    /// <remarks>仅登记当前模块直接管理的子模块；公共集合与私有集合必须是不同集合。</remarks>
    protected TModule RegisterModule<TModule>(ModuleCollection commonModules, string name) where TModule : ModuleBase, new()
    {
        ArgumentNullException.ThrowIfNull(commonModules);
        if (ReferenceEquals(commonModules, Modules))
        {
            throw new ArgumentException("公共集合不能使用当前模块的私有集合。", nameof(commonModules));
        }
        lock (_lifecycleGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopping) throw new InvalidOperationException("模块正在退出，不能登记子模块。");
            var module = commonModules.AddIfMissing<TModule>(name);
            if (ReferenceEquals(module, this)) throw new InvalidOperationException("模块不能将自身登记为子模块。");
            ShareDevicesWith(module);
            Modules.AddReference(module);
            return module;
        }
    }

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
                Name = Name + ".Loop"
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
            bool unfinishedTest;
            lock (_lifecycleGate)
            {
                unfinishedTest = _phaseTestState.HasValue;
                _pendingState = null;
                _phaseTestState = null;
                _cancelPhaseTest = false;
            }
            if (unfinishedTest)
            {
                // 父模块测试故障也要停止所属子树，不能在界面解除互斥后遗留设备动作。
                MarkPhaseTestCancellation();
                SetRunPaused(true);
                EndPausedRun();
                lock (_lifecycleGate)
                {
                    // 当前线程即将返回，不能把自己的空闲请求留给已经结束的循环消费。
                    _state = ModuleState.Idle;
                    _pendingState = null;
                    _cancelPhaseTest = false;
                }
            }
            completion.TrySetResult();
        }
    }

    /// <summary>按状态执行本轮动作，动作真实完成才进入完成状态；完成状态不自动串联下一阶段。</summary>
    private void ExecuteStateCycle(CancellationToken cancellationToken)
    {
        ModuleState state;
        bool phaseTest;
        lock (_lifecycleGate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_pendingState.HasValue)
            {
                _state = _pendingState.Value;
                _pendingState = null;
            }
            state = _state;
            if (_cancelPhaseTest && state == ModuleState.Idle)
            {
                _phaseTestState = null;
                _cancelPhaseTest = false;
            }
            phaseTest = _phaseTestState == state;
        }

        // 状态请求仍正常应用，但暂停期间不再进入旋转或上下料动作；回零不受影响，退出取消始终可执行。
        if (IsPhaseTestCancellationRequested) return;
        if (_runPaused && state is (ModuleState.BeforeRotation or ModuleState.Rotating or ModuleState.AfterRotation or ModuleState.Loading or ModuleState.Unloading)) return;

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
            case ModuleState.Loading:
                completedState = ModuleState.LoadingCompleted;
                break;
            case ModuleState.Unloading:
                completedState = ModuleState.UnloadingCompleted;
                break;
            case ModuleState.Idle:
                completedState = ModuleState.IdleCompleted;
                break;
            default:
                return;
        }
        if (!(phaseTest ? ExecutePhaseTest(state, cancellationToken) : ExecuteLoopAction(state, cancellationToken))) return;

        lock (_lifecycleGate)
        {
            // 退出请求与完成回填使用同一把锁；已取消的动作不能被标记为完成。
            cancellationToken.ThrowIfCancellationRequested();
            if (phaseTest && _cancelPhaseTest) return;
            if (phaseTest) _phaseTestState = null;
            if (completedState == ModuleState.HomingCompleted)
            {
                // 与完成状态在同一临界区提交，取消或异常不能增加完成次数。
                Interlocked.Increment(ref _homeCompletionCount);
            }
            if (completedState == ModuleState.RotationCompleted)
            {
                Interlocked.Increment(ref _rotationCompletionCount);
            }
            Interlocked.Increment(ref _stateCompletionCount);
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

    /// <summary>回零动作默认直接完成；需要设备回零的模块应重写，未完成返回 false，完成返回 true。</summary>
    protected virtual bool ExecuteHome(CancellationToken cancellationToken)
    {
        // 默认空流程不等待设备；取消时仍须退出，完成状态和次数由循环统一提交。
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>旋转前空流程默认完成；具体模块可重写，未完成返回 false，实际完成后返回 true。</summary>
    protected virtual bool ExecuteBeforeRotation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>旋转中空流程默认完成；具体模块可重写，未完成返回 false，实际完成后返回 true。</summary>
    protected virtual bool ExecuteRotation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>旋转后空流程默认完成；具体模块可重写，未完成返回 false，实际完成后返回 true。</summary>
    protected virtual bool ExecuteAfterRotation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return true;
    }

    /// <summary>空闲动作。真实完成返回 true；未完成返回 false，下轮继续调用，默认不报告完成。</summary>
    protected virtual bool ExecuteIdle(CancellationToken cancellationToken) => false;

    /// <summary>一次阶段只下发一次，各循环只读取完成结果，未完成返回 false 让出父模块线程。</summary>
    protected bool ExecuteChildrenPhase(ModuleState requested, ModuleState completed, CancellationToken cancellationToken, string ownerName, IEnumerable<ModuleBase>? phaseChildren = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsPhaseTestCancellationRequested) return false;
        if (_activePhase != requested)
        {
            var children = (phaseChildren ?? Modules.Values).ToArray();
            foreach (var child in children) EnsureChildRunning(child, ownerName);
            var baseline = children.Select(child => child.StateCompletionCount).ToArray();
            foreach (var child in children)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryRequestChildPhase(child, requested)) return false;
            }
            // 固定本次参与实例与基线，旧完成状态不能代替本次动作，也不重复请求已完成的子模块。
            _activePhase = requested;
            _phaseChildren = children;
            _completionBaseline = baseline;
            return false;
        }
        // 先检查全部子模块，不能因为第一个尚未完成就漏掉后面子模块的停止或故障。
        foreach (var child in _phaseChildren!) EnsureChildRunning(child, ownerName);
        for (var index = 0; index < _phaseChildren!.Length; index++)
        {
            var child = _phaseChildren[index];
            if (child.StateCompletionCount <= _completionBaseline![index] || child.State != completed) return false;
        }
        ClearChildrenPhase();
        return true;
    }

    private static void EnsureChildRunning(ModuleBase child, string ownerName)
    {
        if (!child.IsRunning)
            throw new InvalidOperationException($"{ownerName}子模块 {child.Name} 已停止，当前流程无法继续。", child.LastException);
    }

    /// <summary>结束阶段或转为空闲时清除本实例的等待记录，不影响其他父模块的流程。</summary>
    protected void ClearChildrenPhase()
    {
        _activePhase = null;
        _phaseChildren = null;
        _completionBaseline = null;
    }

    /// <summary>状态动作之后执行的通用周期扩展，保留既有单轮入口；阶段业务应重写对应动作方法。</summary>
    /// <remarks>此处不在界面线程执行；更新 UI 时需由调用方遵守框架线程约束。</remarks>
    protected virtual void ExecuteCycle(CancellationToken cancellationToken)
    {
    }

    /// <summary>阻止后续启动，等待自身循环与取消回调结束后递归释放子模块；超时后可重试。</summary>
    public async ValueTask DisposeAsync()
    {
        lock (_lifecycleGate)
        {
            if (_resourcesDisposed) return;
            _disposed = true;
        }
        Exception? exitError = null;
        try
        {
            await ExitAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // 自身循环故障也必须回收子模块，清理完成后再保留原始异常向上传播。
            exitError = error;
        }

        bool canReleaseChildren;
        lock (_lifecycleGate)
        {
            canReleaseChildren = _thread is not { IsAlive: true } && _cancellationTask is not { IsCompleted: false };
            if (canReleaseChildren)
            {
                _cancellation?.Dispose();
                _cancellation = null;
            }
        }
        // 自身线程或取消回调仍在运行时不能先释放其依赖的子模块。
        if (canReleaseChildren)
        {
            try
            {
                await Modules.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error) when (exitError is not null)
            {
                throw new AggregateException($"模块 {Name} 及其子模块释放失败。", exitError, error);
            }
            finally
            {
                // 子模块可能已释放完毕但仍报告循环故障，按真实资源状态记录，避免重复释放。
                if (Modules.Values.All(module => module.ResourcesReleased))
                {
                    lock (_lifecycleGate) _resourcesDisposed = true;
                }
            }
        }
        if (exitError is not null) ExceptionDispatchInfo.Capture(exitError).Throw();
    }
}
