using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.MainModules;

/// <summary>设备主模块，提供整机初始化、回零及旋转中的流程入口。</summary>
public class MainModule : ModuleBase
{
    private volatile bool _runPaused;

    /// <summary>运行流程在单轮动作之间暂停，不中断已经进入的设备调用。</summary>
    public bool IsRunPaused => _runPaused;

    /// <summary>设置协作暂停；恢复后继续当前运行阶段，不重新请求或重置流程状态。</summary>
    public void SetRunPaused(bool paused) => _runPaused = paused;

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
            if (_runPaused) return false;
            var completed = ExecuteRotation(cancellationToken);
            if (completed) _runPaused = false;
            return completed;
        }

        return false;
    }

    /// <summary>执行主模块当前回零流程，结束后由基类切换到回零完成，等待下一次显式请求。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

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

    /// <summary>附属模块停止或故障时终止整机回零，并保留具体模块名及原始异常。</summary>
    private static void EnsureChildRunning(ModuleBase module)
    {
        if (!module.IsRunning)
        {
            throw new InvalidOperationException($"附属模块 {module.Name} 已停止，整机回零无法完成。", module.LastException);
        }
    }

    /// <summary>执行主模块单轮旋转中流程；真实完成时返回 true，否则下轮继续执行。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 当前运行流程执行结束后驻留 RotationCompleted，不在循环中重复运行。
        // 后续加入设备动作时，需在动作实际完成后才返回 true。
        return true;
    }
}
