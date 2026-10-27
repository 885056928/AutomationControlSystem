using Motion.Abstractions;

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
