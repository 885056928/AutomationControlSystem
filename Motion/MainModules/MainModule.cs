using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.MainModules;

/// <summary>设备主模块，提供整机初始化、回零及旋转中的流程入口。</summary>
public class MainModule : ModuleBase
{
    private static readonly TimeSpan HomeDelay = TimeSpan.FromSeconds(5);
    private long _homeCompletionCount;

    /// <summary>已完成的回零流程次数，用于区分上一次完成状态与本次复位请求。</summary>
    public long HomeCompletionCount => Interlocked.Read(ref _homeCompletionCount);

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
            return ExecuteRotation(cancellationToken);
        }

        return false;
    }

    /// <summary>执行主模块当前回零流程，结束后由基类切换到回零完成，等待下一次显式请求。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 按要求在模块线程中等待 5 秒，退出信号可立即中断，避免阻塞界面或拖延关闭。
        cancellationToken.WaitHandle.WaitOne(HomeDelay);
        cancellationToken.ThrowIfCancellationRequested();
        // 当前流程执行到末尾后标记完成，避免循环线程每轮重复进入回零。
        // 后续设备回零动作需在此处执行并确认完成，取消或异常时不能报告完成。
        Interlocked.Increment(ref _homeCompletionCount);
        return true;
    }

    /// <summary>执行主模块单轮旋转中流程；真实完成时返回 true，否则下轮继续执行。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 尚未指定旋转轴、目标及完成条件，接入实际流程前保持旋转中状态。
        return false;
    }
}
