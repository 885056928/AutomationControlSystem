using Motion.Abstractions;
using Motion.Models;
using Motion.Services;
using Motion.SubModules;

namespace Motion.MainModules;

/// <summary>副塔一级模块，统一调度挑料、正面检测和副塔向主塔交接三个子模块。</summary>
public class FlipperModule : ModuleBase
{
    /// <summary>只登记共享子模块，不启动线程；供整机初始化保持原有启动顺序。</summary>
    public void RegisterModules(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        RegisterModule<PickChipModule>(modules, ModuleNames.PickChipModule);
        RegisterModule<IDBModule>(modules, ModuleNames.IDBModule);
        RegisterModule<FlipperToMainModule>(modules, ModuleNames.FlipperToMainModule);
    }

    /// <summary>登记到公共与私有集合后，依次初始化子模块及副塔本身。</summary>
    public void Initialize(ModuleCollection modules)
    {
        RegisterModules(modules);
        Initialize();
    }

    /// <summary>独立使用时补齐三个子模块，整机使用时复用已登记的公共实例，重复初始化不重置生产进度。</summary>
    public override void Initialize()
    {
        Modules.AddIfMissing<PickChipModule>(ModuleNames.PickChipModule);
        Modules.AddIfMissing<IDBModule>(ModuleNames.IDBModule);
        Modules.AddIfMissing<FlipperToMainModule>(ModuleNames.FlipperToMainModule);
        base.Initialize();
    }

    /// <summary>下发三个子模块本次回零请求，全部真实回零完成才报告副塔回零完成。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Homing, ModuleState.HomingCompleted, cancellationToken, "副塔");
    }

    /// <summary>等待三个子模块完成本次旋转前动作，才允许主模块进入旋转中。</summary>
    protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted, cancellationToken, "副塔");
    }

    /// <summary>等待三个子模块完成本次旋转中动作，不在副塔线程直接执行子模块设备指令。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Rotating, ModuleState.RotationCompleted, cancellationToken, "副塔");
    }

    /// <summary>等待三个子模块完成本次旋转后动作，包含生产首轮仅执行旋转后的情况。</summary>
    protected override bool ExecuteAfterRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted, cancellationToken, "副塔");
    }

    /// <summary>结束生产或检查失败进入空闲时清除旧等待记录，避免下一次启动沿用上轮基线。</summary>
    protected override bool ExecuteIdle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ClearChildrenPhase();
        return base.ExecuteIdle(cancellationToken);
    }

}
