using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.MainModules;

/// <summary>设备主模块，提供整机初始化、回零及旋转中的流程入口。</summary>
public class MainModule : ModuleBase
{
    private readonly object _runModeGate = new();
    private bool _singleCycleRequested;
    private long _producedUnits;

    /// <summary>当前登录会话已确认的成品数量。空阶段或旋转次数不会计为产量。</summary>
    public long ProducedUnits => Interlocked.Read(ref _producedUnits);

    /// <summary>由现场工位在确认新增成品实际完成后上报一次，支持两套编带线程分别上报。</summary>
    public void ReportProducedUnits(int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        Interlocked.Add(ref _producedUnits, quantity);
    }

    /// <summary>单次循环已请求且尚未到达旋转后完成边界，不累计重复请求。</summary>
    public bool IsSingleCyclePending
    {
        get
        {
            lock (_runModeGate) return _singleCycleRequested;
        }
    }

    /// <summary>执行至本轮完整循环结束后暂停；已暂停时继续当前阶段，不重置流程。</summary>
    public bool RequestSingleCycle()
    {
        lock (_runModeGate)
        {
            if (!IsRunning || !IsCurrentOrPendingState(ModuleState.Rotating) || _singleCycleRequested) return false;
            _singleCycleRequested = true;
            base.SetRunPaused(false);
            return true;
        }
    }

    /// <summary>手动暂停或正常继续时退出待执行的单步模式，继续后不再自动暂停。</summary>
    public override void SetRunPaused(bool paused)
    {
        lock (_runModeGate)
        {
            _singleCycleRequested = false;
            base.SetRunPaused(paused);
        }
    }

    /// <summary>接受已暂停生产的结束请求，恢复执行至循环边界后下料；返回 true 不代表下料已完成。</summary>
    public bool EndProduction()
    {
        lock (_runModeGate)
        {
            if (!IsRunning || !IsRunPaused || !IsCurrentOrPendingState(ModuleState.Rotating)) return false;
            _singleCycleRequested = false;
            _endProductionRequested = true;
            // 结束上料后继续当前阶段，到循环边界下料；不能直接清空阶段跳过收尾。
            base.SetRunPaused(false);
            return true;
        }
    }

    private enum ProductionStage
    {
        Checking,
        Loading,
        Rotating,
        Unloading
    }
    private ProductionStage _productionStage;
    private bool _endProductionRequested;
    private ModuleBase[]? _stageChildren;
    private long[]? _stageBaseline;
    private bool _stageRequested;
    private Exception? _lastProductionError;

    /// <summary>本次生产故障，线程继续驻留空闲，由界面边界报告原始原因。</summary>
    public Exception? LastProductionError => Volatile.Read(ref _lastProductionError);
    /// <summary>主模块和全部所属模块均已实际空闲，故障清理完成后才允许界面结束本次生产。</summary>
    public bool IsProductionIdle => TreeIsIdle(this);
    private static bool TreeIsIdle(ModuleBase module) => module.IsIdle && module.Modules.Values.All(TreeIsIdle);

    private ModuleState _rotationPhase = ModuleState.AfterRotation;
    private ModuleBase[]? _rotationChildren;
    private long[]? _rotationCompletionBaseline;
    private bool _rotationPhaseStarted;

    private static readonly TimeSpan HomeDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan HomePollInterval = TimeSpan.FromMilliseconds(10);

    /// <summary>初始化私有集合中的所有模块，再启动主模块线程，重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        // 沿用基类的线程生命周期，不在初始化时自动触发回零或旋转。
        base.Initialize();
    }

    /// <summary>将七个一级分支及其下属工位登记到公共与各父模块集合，再递归初始化。</summary>
    /// <remarks>两个集合共享实例；已有实例保持原有状态，公共集合由调用方负责释放。</remarks>
    public void Initialize(ModuleCollection modules)
    {
        RegisterModules(modules);
        Initialize();
    }

    /// <summary>将同一设备上下文传入完整模块树，然后初始化各工位循环。</summary>
    public void Initialize(ModuleCollection modules, ModuleDeviceContext devices)
    {
        ArgumentNullException.ThrowIfNull(modules);
        BindDevices(devices);
        Initialize(modules);
    }

    /// <summary>在启动线程前组装完整层级，让模块测试列表和生产流程访问同一批实例。</summary>
    internal void RegisterModules(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        // 主模块不向集合注册自身，避免误创建另一个主模块或递归初始化。
        RegisterModule<MeasureHighModule>(modules, ModuleNames.MeasureHighModule).RegisterModules(modules);
        RegisterModule<NozzleCheckModule>(modules, ModuleNames.NozzleCheckModule).RegisterModules(modules);
        RegisterModule<WaferLoadUnLoad>(modules, ModuleNames.WaferLoadUnLoad).RegisterModules(modules);
        RegisterModule<FlipperModule>(modules, ModuleNames.FlipperModule).RegisterModules(modules);
        RegisterModule<MainTowerModule>(modules, ModuleNames.MainTowerModule).RegisterModules(modules);
        RegisterModule<DebugModule>(modules, ModuleNames.DebugModule);
        RegisterModule<MonitorModule>(modules, ModuleNames.MonitorModule);
    }

    /// <summary>重写主模块的循环业务，只判断是否回零及是否运行，其他状态保持等待。</summary>
    protected override bool ExecuteLoopAction(ModuleState state, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 使用基类传入的本轮状态，避免与待处理的状态请求形成两套控制标志。
        if (state == ModuleState.Homing)
        {
            return ExecuteHome(cancellationToken);
        }

        if (state == ModuleState.Rotating)
        {
            var completed = ExecuteRotation(cancellationToken);
            if (completed)
            {
                SetRunPaused(false);
                ResetRotationCycle();
            }
            return completed;
        }

        ClearChildrenPhase();
        ResetRotationCycle();
        return false;
    }

    /// <summary>测试整机单阶段时只调度主塔与副塔，旋转中测试不得进入检查、上料和无限生产循环。</summary>
    protected override bool ExecutePhaseTest(ModuleState state, CancellationToken cancellationToken)
    {
        if (state == ModuleState.Homing) return ExecuteHome(cancellationToken);
        var completed = state switch
        {
            ModuleState.BeforeRotation => ModuleState.BeforeRotationCompleted,
            ModuleState.Rotating => ModuleState.RotationCompleted,
            ModuleState.AfterRotation => ModuleState.AfterRotationCompleted,
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
        return ExecuteChildrenPhase(state, completed, cancellationToken, "主模块",
            Modules.Values.Where(module => module is MainTowerModule or FlipperModule));
    }

    /// <summary>执行主模块当前回零流程，结束后由基类切换到回零完成，等待下一次显式请求。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_runModeGate) _singleCycleRequested = false;
        ResetRotationCycle();

        // 只操作本模块私有集合，避免触发公共集合中尚未归属、未初始化的模块。
        var children = Modules.Values.ToArray();
        var previousCompletions = children.Select(module => module.HomeCompletionCount).ToArray();
        foreach (var module in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureChildRunning(module);
            if (!TryRequestChildPhase(module, ModuleState.Homing)) return false;
        }

        // 保留要求的 5 秒流程间隔；该间隔结束不代表附属模块已回零完成。
        var delay = System.Diagnostics.Stopwatch.StartNew();
        while (delay.Elapsed < HomeDelay)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsPhaseTestCancellationRequested) return false;
            cancellationToken.WaitHandle.WaitOne(HomePollInterval);
        }
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsPhaseTestCancellationRequested) return false;
            var allCompleted = true;
            for (var index = 0; index < children.Length; index++)
            {
                var module = children[index];
                EnsureChildRunning(module);
                if (module.HomeCompletionCount <= previousCompletions[index] ||
                    module.State != ModuleState.HomingCompleted)
                {
                    allCompleted = false;
                }
            }
            if (allCompleted) break;
            // 在已有模块线程内等待，退出信号立即唤醒，不创建额外线程或阻塞 UI。
            cancellationToken.WaitHandle.WaitOne(HomePollInterval);
        }
        // 基类仅在本方法成功返回后提交主模块完成状态及次数。
        return true;
    }

    /// <summary>附属模块停止或故障时终止主模块当前流程，并保留具体模块名及原始异常。</summary>
    private static void EnsureChildRunning(ModuleBase module)
    {
        if (!module.IsRunning)
        {
            throw new InvalidOperationException($"附属模块 {module.Name} 已停止，主模块流程无法继续。", module.LastException);
        }
    }

    /// <summary>首轮只调度主塔与副塔的旋转后，之后按旋转前、旋转中、旋转后持续循环。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        // 只串行本层阶段调度，不在锁内调用派生类重写动作，避免设备等待阻塞暂停操作。
        lock (_runModeGate)
        {
            if (IsRunPaused) return false;
            try
            {
                return ExecuteProductionStage(cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException && _productionStage == ProductionStage.Checking)
            {
                // 启动检查异常结束当前流程而非杀死主线程；先停止新动作，保留错误并等待各模块进入空闲。
                var reportedError = error.InnerException is null ? error :
                    new InvalidOperationException($"{error.Message} 原因：{error.GetBaseException().Message}", error);
                Volatile.Write(ref _lastProductionError, reportedError);
                _endProductionRequested = false;
                _singleCycleRequested = false;
                base.SetRunPaused(true);
                EndPausedRun();
                return false;
            }
        }
    }

    /// <summary>按检查、上料、循环、下料推进生产，各子流程均使用自己的线程和完成计数。</summary>
    private bool ExecuteProductionStage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (_productionStage)
        {
            case ProductionStage.Checking:
                if (_stageChildren is null)
                {
                    Volatile.Write(ref _lastProductionError, null);
                    _stageChildren = Modules.Values.Where(module => module is MeasureHighModule or NozzleCheckModule
                        or MTMeasureHigh or FTMeasureHigh or MTNozzleCheck or FTNozzleCheck).ToArray();
                    // 检查故障后允许用户再次开始重试；只在新的人工启动边界重启已故障的检查模块。
                    foreach (var module in _stageChildren)
                    {
                        if (!module.IsRunning && module.LastException is not null) module.Initialize();
                        if (module is StartupCheckGroup group) group.PrepareCheck();
                    }
                }
                if (RunProductionStage(ModuleState.Rotating, ModuleState.RotationCompleted)) AdvanceProductionStage(ProductionStage.Loading);
                return false;
            case ProductionStage.Loading:
                _stageChildren ??= Modules.Values.OfType<WaferLoadUnLoad>().ToArray();
                if (RunProductionStage(ModuleState.Loading, ModuleState.LoadingCompleted)) AdvanceProductionStage(ProductionStage.Rotating);
                return false;
            case ProductionStage.Rotating:
                // 已在循环边界暂停时结束，不额外执行下一轮；中途结束则先完成当前循环。
                if (_endProductionRequested && !_rotationPhaseStarted && _rotationPhase == ModuleState.BeforeRotation)
                {
                    AdvanceProductionStage(ProductionStage.Unloading);
                    return false;
                }
                ExecuteRotationCycle(cancellationToken);
                return false;
            case ProductionStage.Unloading:
                _stageChildren ??= Modules.Values.OfType<WaferLoadUnLoad>().ToArray();
                if (!RunProductionStage(ModuleState.Unloading, ModuleState.UnloadingCompleted)) return false;
                _endProductionRequested = false;
                base.SetRunPaused(true);
                EndPausedRun();
                return true;
            default:
                throw new InvalidOperationException("未定义的主模块生产阶段。");
        }
    }

    /// <summary>每个阶段只请求一次；所有模块本次计数增加且状态完成才允许继续。</summary>
    private bool RunProductionStage(ModuleState requested, ModuleState completed)
    {
        var children = _stageChildren!;
        foreach (var child in children)
        {
            EnsureChildRunning(child);
            if (child is StartupCheckGroup { CheckError: { } error })
                throw new InvalidOperationException(error.Message, error);
        }
        if (!_stageRequested)
        {
            _stageBaseline = children.Select(module => module.StateCompletionCount).ToArray();
            foreach (var child in children) child.ChangeState(requested);
            _stageRequested = true;
            return children.Length == 0;
        }
        for (var index = 0; index < children.Length; index++)
            if (children[index].StateCompletionCount <= _stageBaseline![index] || children[index].State != completed) return false;
        return true;
    }

    private void AdvanceProductionStage(ProductionStage stage)
    {
        _productionStage = stage;
        _stageChildren = null;
        _stageBaseline = null;
        _stageRequested = false;
    }

    /// <summary>在运行模式锁内推进阶段，防止结束请求之后追加旧阶段。</summary>
    private bool ExecuteRotationCycle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // 旋转只调度主塔、副塔；测高、吸嘴检查和上下料由外层生产阶段分别调度。
        // 每轮固定同一组实例，三阶段均等待本轮完成次数增加，避免旧完成状态跳过当前阶段。
        _rotationChildren ??= Modules.Values.Where(module => module is MainTowerModule or FlipperModule).ToArray();
        if (!_rotationPhaseStarted)
        {
            // 先检查所有模块，再依次请求同一阶段；每阶段仅下发一次，后续循环只确认完成。
            foreach (var module in _rotationChildren) EnsureChildRunning(module);
            _rotationCompletionBaseline = _rotationChildren.Select(module => module.StateCompletionCount).ToArray();
            foreach (var module in _rotationChildren)
            {
                cancellationToken.ThrowIfCancellationRequested();
                module.ChangeState(_rotationPhase);
            }
            _rotationPhaseStarted = true;
            return false;
        }

        var completedState = _rotationPhase switch
        {
            ModuleState.BeforeRotation => ModuleState.BeforeRotationCompleted,
            ModuleState.Rotating => ModuleState.RotationCompleted,
            _ => ModuleState.AfterRotationCompleted
        };
        var allCompleted = true;
        for (var index = 0; index < _rotationChildren.Length; index++)
        {
            var module = _rotationChildren[index];
            EnsureChildRunning(module);
            if (module.StateCompletionCount <= _rotationCompletionBaseline![index] || module.State != completedState)
                allCompleted = false;
        }
        if (!allCompleted) return false;

        // 暂停由单轮入口统一处理，保留此处阶段与基线；继续时不会重新下发已经触发的动作。
        _rotationPhaseStarted = false;
        _rotationCompletionBaseline = null;
        _rotationPhase = _rotationPhase switch
        {
            ModuleState.BeforeRotation => ModuleState.Rotating,
            ModuleState.Rotating => ModuleState.AfterRotation,
            _ => ModuleState.BeforeRotation
        };
        if (_rotationPhase == ModuleState.BeforeRotation)
        {
            _rotationChildren = null;
            // 只有全员旋转后完成才消费单步请求；与“继续”串行，避免边界竞争造成意外暂停。
            lock (_runModeGate)
            {
                if (_endProductionRequested)
                {
                    _singleCycleRequested = false;
                    AdvanceProductionStage(ProductionStage.Unloading);
                }
                else if (_singleCycleRequested)
                {
                    _singleCycleRequested = false;
                    base.SetRunPaused(true);
                }
            }
        }
        return false;
    }

    /// <summary>回零或离开运行阶段后清除调度记录，下次开始只执行首轮旋转后。</summary>
    private void ResetRotationCycle()
    {
        // 新生产的首轮省略旋转前和旋转中；旋转后完成后，既有阶段递进自动转为完整循环。
        AdvanceProductionStage(ProductionStage.Checking);
        _rotationPhase = ModuleState.AfterRotation;
        _rotationChildren = null;
        _rotationCompletionBaseline = null;
        _rotationPhaseStarted = false;
    }
}
