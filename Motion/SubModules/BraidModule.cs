using Motion.Abstractions;
using Motion.Models;
using Motion.Services;

namespace Motion.SubModules;

/// <summary>编带模块，统一调度放料、背检、封合、封检、切带、放卷和收卷七个子模块。</summary>
public class BraidModule : ModuleBase
{
    /// <summary>只登记共享子模块，不启动线程；供整机初始化保持原有启动顺序。</summary>
    public void RegisterModules(ModuleCollection modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        RegisterModule<DropChipModule>(modules, ModuleNames.DropChipModule);
        RegisterModule<PDBModule>(modules, ModuleNames.PDBModule);
        RegisterModule<SealingFilm>(modules, ModuleNames.SealingFilm);
        RegisterModule<SDBModule>(modules, ModuleNames.SDBModule);
        RegisterModule<CutBraidModule>(modules, ModuleNames.CutBraidModule);
        RegisterModule<LoadBraid>(modules, ModuleNames.LoadBraid);
        RegisterModule<UnLoadBraid>(modules, ModuleNames.UnLoadBraid);
    }

    /// <summary>登记到公共与私有集合后，依次初始化子模块及编带本身。</summary>
    public void Initialize(ModuleCollection modules)
    {
        RegisterModules(modules);
        Initialize();
    }

    /// <summary>独立使用时补齐七个子模块，整机使用时复用已登记的公共实例，重复初始化不重置生产进度。</summary>
    public override void Initialize()
    {
        Modules.AddIfMissing<DropChipModule>(ModuleNames.DropChipModule);
        Modules.AddIfMissing<PDBModule>(ModuleNames.PDBModule);
        Modules.AddIfMissing<SealingFilm>(ModuleNames.SealingFilm);
        Modules.AddIfMissing<SDBModule>(ModuleNames.SDBModule);
        Modules.AddIfMissing<CutBraidModule>(ModuleNames.CutBraidModule);
        Modules.AddIfMissing<LoadBraid>(ModuleNames.LoadBraid);
        Modules.AddIfMissing<UnLoadBraid>(ModuleNames.UnLoadBraid);
        base.Initialize();
    }

    /// <summary>下发七个子模块本次回零请求，全部真实回零完成才报告编带回零完成。</summary>
    protected override bool ExecuteHome(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Homing, ModuleState.HomingCompleted, cancellationToken, "编带");
    }

    /// <summary>等待七个子模块完成本次旋转前动作，才允许主模块进入旋转中。</summary>
    protected override bool ExecuteBeforeRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.BeforeRotation, ModuleState.BeforeRotationCompleted, cancellationToken, "编带");
    }

    /// <summary>等待七个子模块完成本次旋转中动作，不在编带线程直接执行子模块设备指令。</summary>
    protected override bool ExecuteRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.Rotating, ModuleState.RotationCompleted, cancellationToken, "编带");
    }

    /// <summary>等待七个子模块完成本次旋转后动作，包含生产首轮仅执行旋转后的情况。</summary>
    protected override bool ExecuteAfterRotation(CancellationToken cancellationToken)
    {
        return ExecuteChildrenPhase(ModuleState.AfterRotation, ModuleState.AfterRotationCompleted, cancellationToken, "编带");
    }

    /// <summary>结束生产或检查失败进入空闲时清除旧等待记录，避免下一次启动沿用上轮基线。</summary>
    protected override bool ExecuteIdle(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ClearChildrenPhase();
        return base.ExecuteIdle(cancellationToken);
    }

}
