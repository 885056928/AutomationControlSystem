using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.MainModules;

/// <summary>设备主模块，提供整机初始化、回零及旋转中的流程入口。</summary>
public class MainModule : ModuleBase
{
    private readonly object _runModeGate = new();
    private bool _singleCycleRequested;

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

    /// <summary>仅结束已暂停的生产；循环线程保留，后续开始重新从首轮旋转后调度。</summary>
    public bool EndProduction()
    {
        lock (_runModeGate)
        {
            if (!IsRunning || !IsRunPaused || !IsCurrentOrPendingState(ModuleState.Rotating)) return false;
            _singleCycleRequested = false;
            EndPausedRun();
            return true;
        }
    }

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

    /// <summary>将 MainModules 中的其他模块同时登记到公共与私有集合，再依次初始化。</summary>
    /// <remarks>两个集合共享实例；已有实例保持原有状态，公共集合由调用方负责释放。</remarks>
    public void Initialize(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        // 主模块不向集合注册自身，避免误创建另一个主模块或递归初始化。
        RegisterModule<FTMeasureHigh>(modules, ModuleNames.FTMeasureHigh);
        RegisterModule<MTMeasureHigh>(modules, ModuleNames.MTMeasureHigh);
        RegisterModule<FTNozzleCheck>(modules, ModuleNames.FTNozzleCheck);
        RegisterModule<MTNozzleCheck>(modules, ModuleNames.MTNozzleCheck);
        RegisterModule<WaferLoadUnLoad>(modules, ModuleNames.WaferLoadUnLoad);
        RegisterModule<FlipperModule>(modules, ModuleNames.FlipperModule);
        RegisterModule<MainTowerModule>(modules, ModuleNames.MainTowerModule);
        RegisterModule<DebugModule>(modules, ModuleNames.DebugModule);
        RegisterModule<MonitorModule>(modules, ModuleNames.MonitorModule);

        Initialize();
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

        ResetRotationCycle();
        return false;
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
            module.ChangeState(ModuleState.Homing);
        }

        // 保留要求的 5 秒流程间隔；该间隔结束不代表附属模块已回零完成。
        cancellationToken.WaitHandle.WaitOne(HomeDelay);
        cancellationToken.ThrowIfCancellationRequested();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
            return ExecuteRotationCycle(cancellationToken);
        }
    }

    /// <summary>在运行模式锁内推进阶段，防止结束请求之后追加旧阶段。</summary>
    private bool ExecuteRotationCycle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // 生产旋转只调度主塔、副塔及其派生实现；测高、检测、上下料等模块仍参与初始化和回零。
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
                if (_singleCycleRequested)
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
        _rotationPhase = ModuleState.AfterRotation;
        _rotationChildren = null;
        _rotationCompletionBaseline = null;
        _rotationPhaseStarted = false;
    }
}
