using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.MainModules;

/// <summary>设备主模块，提供整机初始化、回零及旋转中的流程入口。</summary>
public class MainModule : ModuleBase
{
    /// <summary>初始化主模块并启动独立循环线程，重复调用不额外创建线程。</summary>
    public override void Initialize()
    {
        // 沿用基类的线程生命周期，不在初始化时自动触发回零或旋转。
        base.Initialize();
    }

    /// <summary>向指定集合补齐 MainModules 中的其他模块，然后初始化当前主模块。</summary>
    /// <remarks>已有实例保持原有状态；只注册模块，不启动其线程。集合由调用方负责释放。</remarks>
    public void Initialize(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        // 主模块不向集合注册自身，避免误创建另一个主模块或递归初始化。
        modules.AddIfMissing<FTMeasureHigh>(ModuleNames.FTMeasureHigh);
        modules.AddIfMissing<MTMeasureHigh>(ModuleNames.MTMeasureHigh);
        modules.AddIfMissing<FTNozzleCheck>(ModuleNames.FTNozzleCheck);
        modules.AddIfMissing<MTNozzleCheck>(ModuleNames.MTNozzleCheck);
        modules.AddIfMissing<WaferLoadUnLoad>(ModuleNames.WaferLoadUnLoad);
        modules.AddIfMissing<FlipperModule>(ModuleNames.FlipperModule);
        modules.AddIfMissing<MainTowerModule>(ModuleNames.MainTowerModule);
        modules.AddIfMissing<DebugModule>(ModuleNames.DebugModule);
        modules.AddIfMissing<MonitorModule>(ModuleNames.MonitorModule);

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

    /// <summary>执行主模块单轮回零流程；真实完成时返回 true，否则下轮继续执行。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 尚未指定整机回零顺序及完成条件，接入实际流程前保持回零中状态。
        return false;
    }

    /// <summary>执行主模块单轮旋转中流程；真实完成时返回 true，否则下轮继续执行。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 尚未指定旋转轴、目标及完成条件，接入实际流程前保持旋转中状态。
        return false;
    }
}
